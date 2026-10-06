using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public sealed class SentenceFocusRuntimeCoordinator : MonoBehaviour
{
    [SerializeField] private SentenceFocusJudgeController judgeController;
    [SerializeField] private SentenceFocusCurrentSentenceController currentSentenceController;
    [SerializeField] private SentenceFocusHistoryController historyController;
    [SerializeField] private SentenceFocusPointerController pointerController;
    [Tooltip("旧版 UI Fighter 兼容引用。新的 2D Fighter 优先使用 fighter2DController。")]
    [SerializeField] private FighterCharacterController fighterController;
    [Tooltip("新的世界空间 2D Fighter 控制器。")]
    [SerializeField] private Fighter2DCharacterController fighter2DController;
    [SerializeField] private SentenceFocusDustEffectController dustEffectController;
    [Tooltip("由 Fighter 攻击状态驱动文字消失的控制器。为空时运行时自动创建并初始化。")]
    [SerializeField] private FighterAttackTextDisappearController textDisappearController;
    [Tooltip("单行文字传送带控制器。为空时运行时自动创建；建议将其加入场景后调节速度参数。")]
    [SerializeField] private SentenceFocusConveyorController conveyorController;
    [Tooltip("多配音逐句音频控制器。为空时运行时自动查找或创建。")]
    [SerializeField] private SentenceFocusAudioController audioController;
    [SerializeField, Min(0f)] private float characterDisappearDuration = 0.2f;
    [Tooltip("输出验证批次、句子完成状态和下一目标日志。仅用于诊断。") ]
    [SerializeField] private bool logPositionDiagnostics;

    private sealed class PendingBatch
    {
        public JudgeBatchResult result;
        public bool sentenceCompleted;
        public bool attackAlreadyPlayed;
    }

    private readonly Queue<PendingBatch> _pendingBatches = new Queue<PendingBatch>();
    private Coroutine _batchCoroutine;

    private void Awake()
    {
        // 进入 Play 后立即创建数据流日志文件，即使用户尚未输入任何字母。
        SentenceFocusDataFlowLogger.Instance.ToString();

        if (dustEffectController == null)
        {
            dustEffectController = GetComponent<SentenceFocusDustEffectController>();
        }
        if (dustEffectController == null)
        {
            dustEffectController = gameObject.AddComponent<SentenceFocusDustEffectController>();
        }

        if (textDisappearController == null)
        {
            textDisappearController = GetComponent<FighterAttackTextDisappearController>();
        }
        if (textDisappearController == null)
        {
            textDisappearController = gameObject.AddComponent<FighterAttackTextDisappearController>();
        }
        textDisappearController.Initialize(currentSentenceController, fighter2DController);

        if (conveyorController == null)
        {
            conveyorController = GetComponent<SentenceFocusConveyorController>();
        }
        if (conveyorController == null)
        {
            // 优先使用场景中用户已经配置好的传送带组件，避免在协调器对象上
            // 自动创建一份仍使用默认速度参数的隐藏实例。
            conveyorController = FindFirstObjectByType<SentenceFocusConveyorController>();
        }
        if (conveyorController == null)
        {
            conveyorController = gameObject.AddComponent<SentenceFocusConveyorController>();
        }
        conveyorController.Initialize(currentSentenceController);

        if (audioController == null)
        {
            audioController = FindFirstObjectByType<SentenceFocusAudioController>();
        }
        if (audioController == null)
        {
            audioController = gameObject.AddComponent<SentenceFocusAudioController>();
        }
    }

    private void OnEnable()
    {
        if (judgeController != null)
        {
            judgeController.BatchJudged += HandleBatchJudged;
        }
    }

    private void OnDisable()
    {
        if (_batchCoroutine != null)
        {
            StopCoroutine(_batchCoroutine);
            _batchCoroutine = null;
        }
        _pendingBatches.Clear();

        if (judgeController != null)
        {
            judgeController.BatchJudged -= HandleBatchJudged;
        }
    }

    public bool NotifyTypingStarted()
    {
        int targetArticleIndex;
        if (historyController != null && judgeController != null &&
            judgeController.TryGetCurrentTargetArticleIndex(out targetArticleIndex))
        {
            historyController.ShowPageForArticleIndex(targetArticleIndex);
        }

        if (fighter2DController == null || fighter2DController.IsBusy)
        {
            SentenceFocusDataFlowLogger.LogFlow(
                "ATTACK_REQUEST rejected fighter=" + (fighter2DController != null ? fighter2DController.CurrentState.ToString() : "<null>"));
            return false;
        }

        // 当前默认动作统一使用 Attack；Attack2 配置保留给后续动作替换。
        fighter2DController.BeginAttack();
        SentenceFocusDataFlowLogger.LogFlow("ATTACK_REQUEST accepted source=typing");
        return true;
    }

    public void NotifyTypingSubmitted()
    {
        if (fighter2DController != null)
        {
            fighter2DController.StopAttackAndReturnToIdle();
        }

        SentenceFocusDataFlowLogger.LogFlow("ATTACK_STOP source=space");
    }

    private void HandleBatchJudged(JudgeBatchResult result, bool sentenceCompleted, bool attackAlreadyPlayed)
    {
        if (result == null || result.characterResults == null)
        {
            SentenceFocusDataFlowLogger.LogFlow("BATCH_RECEIVED ignored result=<null>");
            return;
        }

        SentenceFocusDataFlowLogger.LogFlow(
            "BATCH_RECEIVED count=" + result.characterResults.Count +
            " sentenceCompleted=" + sentenceCompleted +
            " attackAlreadyPlayed=" + attackAlreadyPlayed +
            " queueBefore=" + _pendingBatches.Count);

        _pendingBatches.Enqueue(new PendingBatch
        {
            result = result,
            sentenceCompleted = sentenceCompleted,
            attackAlreadyPlayed = attackAlreadyPlayed
        });

        if (_batchCoroutine == null)
        {
            _batchCoroutine = StartCoroutine(ProcessPendingBatches());
        }
    }

    private IEnumerator ProcessPendingBatches()
    {
        bool sentenceCompletedAfterQueue = false;
        bool hasAcceptedBatch = false;

        while (true)
        {
            while (_pendingBatches.Count > 0)
            {
                PendingBatch pendingBatch = _pendingBatches.Dequeue();
                if (pendingBatch != null && pendingBatch.result != null)
                {
                    SentenceFocusDataFlowLogger.LogFlow(
                        "BATCH_DEQUEUE remaining=" + _pendingBatches.Count +
                        " attackAlreadyPlayed=" + pendingBatch.attackAlreadyPlayed);
                    sentenceCompletedAfterQueue = pendingBatch.sentenceCompleted;
                    hasAcceptedBatch |= HasAcceptedResults(pendingBatch.result);

                    yield return ProcessBatch(pendingBatch.result, pendingBatch.attackAlreadyPlayed);

                    if (pendingBatch.sentenceCompleted && audioController != null)
                    {
                        audioController.EnqueueSentence(pendingBatch.result.sentenceIndex);
                    }

                    // 当前视觉句完成后，先等待它的传送带内容离场并加载下一句，
                    // 再处理队列中可能已经提前验证的下一句结果。否则下一句结果会
                    // 因视觉句索引尚未切换而永久等待，导致下一句无法出现。
                    if (conveyorController != null && pendingBatch.sentenceCompleted)
                    {
                        while (conveyorController.HasPendingItems)
                        {
                            yield return null;
                        }

                        conveyorController.RequestSentenceCompletion();
                        LoadNextSentenceIfAvailable(GetNextSentenceIndex());
                    }
                }
            }

            if (conveyorController != null && conveyorController.HasPendingItems)
            {
                yield return null;
                continue;
            }

            break;
        }

        if (conveyorController != null)
        {
            if (sentenceCompletedAfterQueue)
            {
                conveyorController.RequestSentenceCompletion();
            }
        }
        else
        {
            yield return FinishQueueAndMove(sentenceCompletedAfterQueue, hasAcceptedBatch);
        }

        if (pointerController != null)
        {
            pointerController.SetVisible(true);
        }
        _batchCoroutine = null;
    }

    private static bool IsAccepted(JudgeCharacterResult characterResult)
    {
        return characterResult != null &&
            (characterResult.verdict == JudgeVerdict.PASS || characterResult.verdict == JudgeVerdict.FUZZY_PASS);
    }

    private IEnumerator ProcessBatch(JudgeBatchResult result, bool attackAlreadyPlayed)
    {
        List<JudgeCharacterResult> accepted = new List<JudgeCharacterResult>();
        bool hasFailure = false;
        for (int i = 0; i < result.characterResults.Count; i++)
        {
            JudgeCharacterResult characterResult = result.characterResults[i];
            if (characterResult == null)
            {
                break;
            }

            if (IsAccepted(characterResult) && !hasFailure)
            {
                accepted.Add(characterResult);
            }
            else
            {
                hasFailure = true;
            }
        }

        bool useFighter2D = fighter2DController != null;
        if (accepted.Count > 0 && currentSentenceController != null)
        {
            RectTransform firstTarget = null;
            currentSentenceController.TryGetCharacter(accepted[0].articleIndex, out firstTarget);
            if (firstTarget != null && pointerController != null)
            {
                pointerController.SetVisible(false);
            }

            if (useFighter2D)
            {
                if (conveyorController != null)
                {
                    conveyorController.EnqueueAccepted(accepted);
                }
            }
            else if (fighterController != null && firstTarget != null)
            {
                yield return fighterController.PlayLightHitAndWait(firstTarget, false);
            }
        }

        if (!useFighter2D)
        {
            for (int i = 0; i < accepted.Count; i++)
            {
                JudgeCharacterResult characterResult = accepted[i];
                if (currentSentenceController != null && currentSentenceController.TryGetCharacter(characterResult.articleIndex, out RectTransform targetCharacter))
                {
                    yield return currentSentenceController.DisappearCharacter(characterResult.articleIndex, characterDisappearDuration);
                    yield return currentSentenceController.DisappearNonTypeableCharactersAfter(characterResult.articleIndex, characterDisappearDuration);
                }
            }
        }

        for (int i = 0; i < accepted.Count; i++)
        {
            JudgeCharacterResult characterResult = accepted[i];
            if (historyController != null)
            {
                historyController.RevealCharacter(characterResult.articleIndex);
            }
            if (pointerController != null)
            {
                pointerController.MarkVerified(characterResult.articleIndex);
            }
        }

        LogPositionDiagnostics("BATCH accepted=" + accepted.Count + " verified=" + string.Join(",", judgeController != null ? new List<int>(judgeController.VerifiedIndices) : new List<int>()));
    }

    private IEnumerator FinishQueueAndMove(bool sentenceCompleted, bool hasAcceptedBatch)
    {
        if (!hasAcceptedBatch)
        {
            if (pointerController != null)
            {
                pointerController.SetVisible(true);
            }
            yield break;
        }

        bool useFighter2D = fighter2DController != null;
        if (useFighter2D)
        {
            while (fighter2DController.IsBusy)
            {
                yield return null;
            }

            RectTransform nextTarget = null;
            if (currentSentenceController != null && judgeController != null)
            {
                SentenceFocusContentUnit nextUnit = currentSentenceController.GetFirstUnverifiedUnit(
                    new HashSet<int>(judgeController.VerifiedIndices));
                if (nextUnit != null)
                {
                    currentSentenceController.TryGetCharacter(nextUnit.articleIndex, out nextTarget);
                }
            }

            bool actualSentenceCompleted = sentenceCompleted || nextTarget == null;
            LogPositionDiagnostics("QUEUE_EMPTY nextTarget=" + (nextTarget != null ? nextTarget.name : "<null>") + " branch=" + (actualSentenceCompleted ? "RETURN_SPAWN" : "MOVE_NEXT"));
            SentenceFocusDataFlowLogger.LogFlow(
                "QUEUE_EMPTY nextTarget=" + (nextTarget != null ? nextTarget.name : "<null>") +
                " branch=" + (actualSentenceCompleted ? "RETURN_SPAWN" : "MOVE_NEXT"));

            if (!actualSentenceCompleted && nextTarget != null)
            {
                // 队列清空后只定位一次：不再执行向右移动、Run 动画或碰撞停止。
                fighter2DController.TeleportToTargetArea(nextTarget);
            }
            else
            {
                // 整句完成后直接回到 SpawnPoint，不播放 Run。
                fighter2DController.TeleportToSpawnPoint();

                LoadNextSentenceIfAvailable(GetNextSentenceIndex());
            }
        }

        if (pointerController != null)
        {
            pointerController.SetVisible(true);
        }
    }

    private int GetNextSentenceIndex()
    {
        if (currentSentenceController == null || currentSentenceController.ArticleData == null)
        {
            return -1;
        }

        int candidateIndex = currentSentenceController.SentenceIndex + 1;
        return candidateIndex < currentSentenceController.ArticleData.Sentences.Count ? candidateIndex : -1;
    }

    private static bool HasAcceptedResults(JudgeBatchResult result)
    {
        if (result == null || result.characterResults == null)
        {
            return false;
        }

        if (result.characterResults.Count == 0)
        {
            return false;
        }

        for (int i = 0; i < result.characterResults.Count; i++)
        {
            JudgeCharacterResult characterResult = result.characterResults[i];
            if (characterResult == null || !IsAccepted(characterResult))
            {
                return false;
            }
        }

        return true;
    }

    private void LogPositionDiagnostics(string message)
    {
        if (logPositionDiagnostics)
        {
            Debug.Log("[FIGHTER_FLOW] " + message, this);
        }
    }

    private void LoadNextSentenceIfAvailable(int nextSentenceIndex)
    {
        if (nextSentenceIndex < 0 || currentSentenceController == null || currentSentenceController.ArticleData == null)
        {
            return;
        }

        currentSentenceController.LoadSentence(currentSentenceController.ArticleData, nextSentenceIndex);
        if (pointerController != null)
        {
            pointerController.ResetForSentence();
        }
        if (judgeController != null)
        {
            judgeController.ResetCurrentSentenceProgress();
        }
    }
}
