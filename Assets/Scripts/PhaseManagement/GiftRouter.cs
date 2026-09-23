using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// TikTok Liveのギフト情報を受信し、PhaseManagerの現在フェーズ（GamePhase / RestPhase）
/// に応じてキャラクターのAnimatorステートやエフェクトを動的に振り分けるルーター。
/// </summary>
[DisallowMultipleComponent]
public sealed class GiftRouter : MonoBehaviour
{
    public static GiftRouter Instance { get; private set; }

    [System.Serializable]
    public class CharacterSlot
    {
        [Tooltip("キャラクター識別名（例: Kuroe, Ruru）")]
        public string characterId = "Kuroe";

        [Tooltip("対象アバターのAnimator")]
        public Animator animator;

        [Tooltip("ギフト着弾エフェクトやアイテムを生成する基準位置（頭上・胸など）")]
        public Transform giftImpactAnchor;
    }

    [Header("フェーズ管理連携")]
    [Tooltip("未割り当ての場合はPhaseManager.Instanceを自動参照します")]
    [SerializeField] private PhaseManager phaseManager;

    [Header("ターゲットキャラクター設定")]
    [SerializeField] private List<CharacterSlot> characters = new List<CharacterSlot>();

    [Header("Animator パラメータ設定 (GamePhase: 試合中リアクション)")]
    [Tooltip("tiktok等の被弾・妨害系ギフト受信時に発火するトリガー名")]
    [SerializeField] private string hitReactionTrigger = "HitReaction";

    [Tooltip("バラ等の応援・バフ系ギフト受信時に発火するトリガー名")]
    [SerializeField] private string cheerUpTrigger = "CheerUp";

    [Tooltip("汎用フォールバック用の上半身リアクショントリガー名")]
    [SerializeField] private string fallbackReactionTrigger = "GiftHit";

    [Tooltip("Avatar Maskが適用されている上半身レイヤー名（下半身のゲーム操作を阻害しない）")]
    [SerializeField] private string upperBodyLayerName = "UpperBody";

    [Tooltip("上半身マスクレイヤーを使用するか (falseの場合はBaseLayerへ発火)")]
    [SerializeField] private bool useUpperBodyMaskLayer = true;

    [Header("Animator パラメータ設定 (RestPhase: ダンス)")]
    [Tooltip("RestPhase中に発火するダンストリガー名")]
    [SerializeField] private string restDanceTrigger = "DanceTrigger";

    [Tooltip("ダンスの種類を指定する整数パラメータ名（任意）")]
    [SerializeField] private string danceIdParam = "DanceId";

    [Header("ギフトエフェクト Prefab（オプション）")]
    [Tooltip("バラ受領時にスポーンするPrefab (Assets/Rose.prefab 等)")]
    [SerializeField] private GameObject rosePrefab;

    [Tooltip("TikTokロゴ受領時にスポーンするPrefab (Assets/TikTok.prefab 等)")]
    [SerializeField] private GameObject tiktokPrefab;

    [Tooltip("スポーンしたPrefabを破棄するまでの時間 (秒)")]
    [SerializeField] private float prefabLifeTime = 3f;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    private void Start()
    {
        if (phaseManager == null)
        {
            phaseManager = PhaseManager.Instance != null ? PhaseManager.Instance : FindFirstObjectByType<PhaseManager>();
        }

        // 上半身レイヤーの初期ウェイトを確認
        InitializeUpperBodyLayers();
    }

    private void InitializeUpperBodyLayers()
    {
        foreach (var character in characters)
        {
            if (character.animator == null) continue;

            int layerIndex = character.animator.GetLayerIndex(upperBodyLayerName);
            if (layerIndex >= 0)
            {
                // 上半身レイヤーのウェイトを1.0（有効）にしておく
                character.animator.SetLayerWeight(layerIndex, 1.0f);
            }
        }
    }

    /// <summary>
    /// 外部（UnityHttpServer / TikTokLiveBridge等）からギフト情報を受信した際のエントリポイント。
    /// </summary>
    /// <param name="giftName">ギフト名（"tiktok", "rose", "バラ" 等）</param>
    /// <param name="senderUser">送信者ユーザー名</param>
    /// <param name="repeatCount">個数（コンボ数）</param>
    /// <param name="targetCharacterId">対象キャラクター（"Kuroe", "Ruru", "all" など）</param>
    public void RouteGift(string giftName, string senderUser, int repeatCount = 1, string targetCharacterId = "all")
    {
        if (string.IsNullOrWhiteSpace(giftName)) return;

        StreamPhase currentPhase = (phaseManager != null) ? phaseManager.CurrentPhase : StreamPhase.GamePhase;

        Debug.Log($"<color=#FF5599>[GiftRouter]</color> ギフト受信: '{giftName}' x{repeatCount} by {senderUser} (現在フェーズ: {currentPhase}, ターゲット: {targetCharacterId})");

        // 該当するターゲットキャラクターを抽出
        List<CharacterSlot> targets = GetTargetCharacters(targetCharacterId);
        if (targets.Count == 0)
        {
            Debug.LogWarning($"[GiftRouter] ターゲット '{targetCharacterId}' に該当するキャラクターが見つかりません。");
            return;
        }

        foreach (var target in targets)
        {
            if (target.animator == null) continue;

            if (currentPhase == StreamPhase.GamePhase)
            {
                // ==========================================
                // 1. GamePhase: 上半身リアクションの再生
                // ==========================================
                ExecuteGamePhaseReaction(target, giftName, repeatCount);
            }
            else
            {
                // ==========================================
                // 2. RestPhase: ダンスモーションの再生
                // ==========================================
                ExecuteRestPhaseDance(target, giftName, repeatCount);
            }

            // ギフト着弾Prefab（バラやTikTokロゴ）の生成
            SpawnGiftVisual(target, giftName);
        }
    }

    /// <summary>
    /// GamePhase中: 試合中ギフトリアクション
    /// - バラ等の応援系 ➔ CheerUp
    /// - tiktok等の被弾系 ➔ HitReaction
    /// Avatar Mask 上半身レイヤーを活用し、下半身の移動・ゲーム操作を阻害せずに再生します。
    /// 全身リアクションの場合でも、再生完了後にスムーズに Idle / Run ステートに復帰します。
    /// </summary>
    private void ExecuteGamePhaseReaction(CharacterSlot target, string giftName, int repeatCount)
    {
        Animator anim = target.animator;
        string lower = giftName.ToLowerInvariant();

        // ギフト種別の判定
        string triggerToFire;
        if (lower.Contains("rose") || lower.Contains("バラ") || lower.Contains("ばら") || lower.Contains("cheer") || lower.Contains("heart") || lower.Contains("応援"))
        {
            triggerToFire = cheerUpTrigger;
        }
        else if (lower.Contains("tiktok") || lower.Contains("hit") || lower.Contains("bomb") || lower.Contains("punch") || lower.Contains("被弾"))
        {
            triggerToFire = hitReactionTrigger;
        }
        else
        {
            triggerToFire = fallbackReactionTrigger;
        }

        // 上半身マスクレイヤーのウェイトを1.0にして下半身の歩行・待機を維持
        if (useUpperBodyMaskLayer)
        {
            int layerIndex = anim.GetLayerIndex(upperBodyLayerName);
            if (layerIndex >= 0)
            {
                anim.SetLayerWeight(layerIndex, 1.0f);
            }
        }

        // トリガーを発火
        anim.SetTrigger(triggerToFire);

        Debug.Log($"<color=#00DDFF>[GiftRouter -> GamePhase]</color> {target.characterId} の試合中リアクション({triggerToFire})を発火しました (ギフト: '{giftName}' x{repeatCount})。");
    }

    /// <summary>
    /// RestPhase中: アイドル・休憩・ダンスタイム用のアニメーションを全身再生
    /// </summary>
    private void ExecuteRestPhaseDance(CharacterSlot target, string giftName, int repeatCount)
    {
        Animator anim = target.animator;

        // ギフトの種類によってダンスのバリエーションを切り替える（例）
        int danceId = DetermineDanceId(giftName);
        if (!string.IsNullOrEmpty(danceIdParam))
        {
            anim.SetInteger(danceIdParam, danceId);
        }

        // ダンストリガーを発火
        anim.SetTrigger(restDanceTrigger);

        Debug.Log($"<color=#FF8800>[GiftRouter -> RestPhase]</color> {target.characterId} のダンスモーション({restDanceTrigger}, ID: {danceId})を発火しました。");
    }

    private int DetermineDanceId(string giftName)
    {
        string lower = giftName.ToLowerInvariant();
        if (lower.Contains("tiktok")) return 1;
        if (lower.Contains("rose") || lower.Contains("バラ") || lower.Contains("ばら")) return 2;
        return 0; // デフォルトダンス
    }

    /// <summary>
    /// ギフトの3Dオブジェクト（バラ / TikTok）を着弾位置にスポーン
    /// </summary>
    private void SpawnGiftVisual(CharacterSlot target, string giftName)
    {
        GameObject prefabToSpawn = null;
        string lower = giftName.ToLowerInvariant();

        if (lower.Contains("rose") || lower.Contains("バラ") || lower.Contains("ばら"))
        {
            prefabToSpawn = rosePrefab;
        }
        else if (lower.Contains("tiktok"))
        {
            prefabToSpawn = tiktokPrefab;
        }

        if (prefabToSpawn != null)
        {
            Vector3 spawnPos = (target.giftImpactAnchor != null)
                ? target.giftImpactAnchor.position
                : target.animator.transform.position + Vector3.up * 1.5f;

            GameObject instance = Instantiate(prefabToSpawn, spawnPos, Quaternion.identity);
            Destroy(instance, prefabLifeTime);
        }
    }

    private List<CharacterSlot> GetTargetCharacters(string targetId)
    {
        var result = new List<CharacterSlot>();
        if (string.Equals(targetId, "all", StringComparison.OrdinalIgnoreCase))
        {
            result.AddRange(characters);
        }
        else
        {
            foreach (var slot in characters)
            {
                if (string.Equals(slot.characterId, targetId, StringComparison.OrdinalIgnoreCase))
                {
                    result.Add(slot);
                }
            }
        }
        return result;
    }
}
