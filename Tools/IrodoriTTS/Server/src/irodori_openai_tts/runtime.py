from __future__ import annotations

import logging
import threading
import time
from collections import OrderedDict
from pathlib import Path
from typing import Any

from irodori_tts.inference_runtime import (
    InferenceRuntime,
    RuntimeKey,
    default_runtime_device,
    download_hf_checkpoint,
)

from .config import Settings

logger = logging.getLogger(__name__)


class RuntimeLoadTimeoutError(RuntimeError):
    pass


class RuntimeManager:
    def __init__(self, settings: Settings) -> None:
        self.settings = settings
        self._lock = threading.Lock()
        self._runtime: InferenceRuntime | None = None
        self._checkpoint_path: str | None = None

    def get(self) -> InferenceRuntime:
        if self._runtime is not None:
            return self._runtime

        timeout = float(self.settings.model_load_timeout)
        acquired = self._lock.acquire(timeout=max(timeout, 0.0))
        if not acquired:
            raise RuntimeLoadTimeoutError(
                f"Model is still loading. Retry after a moment. timeout={timeout:.1f}s"
            )

        try:
            if self._runtime is None:
                logger.info("loading runtime")
                t0 = time.perf_counter()
                self._checkpoint_path = self._resolve_checkpoint_path()
                logger.info("checkpoint resolved: %s", self._checkpoint_path)
                self._runtime = InferenceRuntime.from_key(
                    RuntimeKey(
                        checkpoint=self._checkpoint_path,
                        model_device=self._resolve_device(self.settings.model_device),
                        codec_repo=str(self.settings.codec_repo),
                        model_precision=str(self.settings.model_precision),
                        codec_device=self._resolve_device(self.settings.codec_device),
                        codec_precision=str(self.settings.codec_precision),
                        codec_deterministic_encode=bool(self.settings.codec_deterministic_encode),
                        codec_deterministic_decode=bool(self.settings.codec_deterministic_decode),
                        compile_model=bool(self.settings.compile_model),
                        compile_dynamic=bool(self.settings.compile_dynamic),
                    )
                )
                self._install_reference_cache(self._runtime)
                elapsed = time.perf_counter() - t0
                logger.info("runtime loaded in %.2fs", elapsed)
            return self._runtime
        finally:
            self._lock.release()

    @staticmethod
    def _install_reference_cache(runtime: InferenceRuntime) -> None:
        """Reuse encoded reference voices instead of encoding the same WAV every line.

        Character reference encoding is immutable for a request configuration and takes
        several seconds on the CPU codec. The synthesis server serializes requests, so a
        small process-local LRU is sufficient and avoids adding GPU concurrency.
        """
        original = runtime._load_reference_latent
        cache: OrderedDict[tuple[Any, ...], tuple[Any, Any]] = OrderedDict()
        cache_limit = 8

        def path_identity(path: str) -> tuple[str, int, int]:
            resolved = Path(path).resolve()
            stat = resolved.stat()
            return str(resolved), stat.st_mtime_ns, stat.st_size

        def cached_load_reference_latent(*, req: Any, batch_size: int, messages: list[str]):
            wav_paths = ([req.ref_wav] if req.ref_wav is not None else []) + list(req.ref_wavs or [])
            latent_paths = ([req.ref_latent] if req.ref_latent is not None else []) + list(req.ref_latents or [])
            # no_ref tensors are cheap; only cache stable file-backed character references.
            if not wav_paths and not latent_paths:
                return original(req=req, batch_size=batch_size, messages=messages)

            try:
                key = (
                    batch_size,
                    tuple(path_identity(path) for path in wav_paths),
                    tuple(path_identity(path) for path in latent_paths),
                    req.ref_normalize_db,
                    bool(req.ref_ensure_max),
                    req.max_ref_seconds,
                )
            except (OSError, TypeError, ValueError):
                return original(req=req, batch_size=batch_size, messages=messages)

            cached = cache.get(key)
            if cached is not None:
                cache.move_to_end(key)
                messages.append("info: reused cached reference voice latent.")
                return cached

            result = original(req=req, batch_size=batch_size, messages=messages)
            cache[key] = result
            cache.move_to_end(key)
            while len(cache) > cache_limit:
                cache.popitem(last=False)
            return result

        runtime._load_reference_latent = cached_load_reference_latent

    @property
    def checkpoint_path(self) -> str | None:
        return self._checkpoint_path

    @property
    def is_loaded(self) -> bool:
        return self._runtime is not None

    @property
    def is_loading(self) -> bool:
        return self._runtime is None and self._lock.locked()

    def _resolve_checkpoint_path(self) -> str:
        if self.settings.checkpoint is not None and str(self.settings.checkpoint).strip() != "":
            path = Path(str(self.settings.checkpoint)).expanduser()
            if not path.is_file():
                raise FileNotFoundError(f"Checkpoint not found: {path}")
            return str(path)

        repo_id = str(self.settings.hf_checkpoint).strip()
        if repo_id == "":
            raise ValueError("Set IRODORI_CHECKPOINT or IRODORI_HF_CHECKPOINT.")
        logger.info("downloading checkpoint assets from hf://%s", repo_id)
        t0 = time.perf_counter()
        path = download_hf_checkpoint(repo_id)
        elapsed = time.perf_counter() - t0
        logger.info("checkpoint download/cache lookup completed in %.2fs", elapsed)
        return path

    @staticmethod
    def _resolve_device(value: str) -> str:
        raw = str(value).strip().lower()
        if raw in {"", "auto"}:
            return default_runtime_device()
        return str(value)
