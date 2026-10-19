using System;
using UnityEngine;

// The minigame (GamePhase) was removed. RestPhase keeps its old value (1) for serialized data.
public enum StreamPhase { RestPhase = 1 }

[DisallowMultipleComponent]
public sealed class PhaseManager : MonoBehaviour
{
    public static PhaseManager Instance { get; private set; }
    public StreamPhase CurrentPhase => StreamPhase.RestPhase;
    public float RemainingSeconds => float.PositiveInfinity;
    public float ElapsedSeconds => Time.unscaledTime;
    public float CurrentPhaseDuration => float.PositiveInfinity;
    public float PhaseProgress => 0f;
    public bool IsPaused => false;
    public bool IsRunning => true;
    public event Action<StreamPhase, StreamPhase> OnPhasePreparing;
    public event Action<StreamPhase, StreamPhase> OnPhaseChanged;
    public event Action OnRestPhaseStarted;
    public event Action<float, float> OnTimerTick;
    private void Awake() { Instance = this; }
    private void Start() { OnRestPhaseStarted?.Invoke(); }
    private void OnDestroy() { if (Instance == this) Instance = null; }
    public void StartPhaseLoop(StreamPhase ignored = StreamPhase.RestPhase) { }
    public void Pause() { }
    public void Resume() { }
    public void SkipCurrentPhase() { }
    public void SwitchPhase(StreamPhase ignored) { }
    public void SetDurations(float ignoredGameDuration, float ignoredRestDuration) { }
}
