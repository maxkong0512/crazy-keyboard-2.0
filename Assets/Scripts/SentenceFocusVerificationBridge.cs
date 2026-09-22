using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 将已有 PracticeController 验证结果接入 Sentence Focus 显示层。
/// PracticeController 仍然是输入、判定和进度的唯一来源；本组件只负责显示和动画编排。
/// </summary>
[DisallowMultipleComponent]
public sealed class SentenceFocusVerificationBridge : MonoBehaviour
{
    [Header("验证来源")]
    [SerializeField] private PracticeController practiceController;

    [Header("当前句显示")]
    [SerializeField] private CurrentSentenceDisplayController currentSentenceDisplay;
    [SerializeField] private TypingPositionPointer typingPositionPointer;

    [Header("动画与历史")]
    [SerializeField] private FighterReactionController fighterReactionController;
    [SerializeField] private VerifiedTextLayout2Controller verifiedTextLayout2Controller;
    [SerializeField] private bool loadCurrentSentenceOnEnable = true;

    private SentenceVerificationBatch _lastAnimatedBatch;

    private void OnEnable()
    {
        if (practiceController != null)
        {
            practiceController.BatchValidated += HandleBatchValidated;
        }

        if (fighterReactionController != null)
        {
            fighterReactionController.CharacterHitCompleted += HandleCharacterHitCompleted;
            fighterReactionController.BatchFinished += HandleBatchFinished;
        }

        if (loadCurrentSentenceOnEnable)
        {
            RefreshCurrentSentenceFromPractice();
        }
    }

    private void OnDisable()
    {
        if (practiceController != null)
        {
            practiceController.BatchValidated -= HandleBatchValidated;
        }

        if (fighterReactionController != null)
        {
            fighterReactionController.CharacterHitCompleted -= HandleCharacterHitCompleted;
            fighterReactionController.BatchFinished -= HandleBatchFinished;
        }
    }

    [ContextMenu("从 PracticeController 加载当前句")]
    public void RefreshCurrentSentenceFromPractice()
    {
        if (practiceController == null || currentSentenceDisplay == null)
        {
            return;
        }

        ArticleData article = practiceController.CurrentArticleData;
        if (article == null)
        {
            return;
        }

        currentSentenceDisplay.LoadSentence(article, practiceController.CurrentSentenceIndex);
        BindPointerToFirstCharacter();
    }

    private void HandleBatchValidated(JudgeBatchResult result)
    {
        if (result == null || practiceController == null || currentSentenceDisplay == null)
        {
            return;
        }

        ArticleData article = practiceController.CurrentArticleData;
        if (article == null)
        {
            return;
        }

        if (currentSentenceDisplay.ArticleData != article || currentSentenceDisplay.GeneratedCharacters.Count == 0)
        {
            currentSentenceDisplay.LoadSentence(article, practiceController.CurrentSentenceIndex);
        }

        List<SentenceCharacterView> accepted = new List<SentenceCharacterView>();
        List<SentenceCharacterView> rejected = new List<SentenceCharacterView>();
        if (result.characterResults != null)
        {
            for (int i = 0; i < result.characterResults.Count; i++)
            {
                JudgeCharacterResult characterResult = result.characterResults[i];
                if (characterResult == null || !currentSentenceDisplay.TryGetCharacter(characterResult.articleIndex, out SentenceCharacterView view))
                {
                    continue;
                }

                if (characterResult.verdict == JudgeVerdict.PASS || characterResult.verdict == JudgeVerdict.FUZZY_PASS)
                {
                    accepted.Add(view);
                }
                else if (characterResult.verdict == JudgeVerdict.FAIL)
                {
                    rejected.Add(view);
                }
            }
        }

        bool sentenceCompleted = practiceController.CurrentSentenceIndex != currentSentenceDisplay.CurrentSentenceIndex;
        if (accepted.Count == 0)
        {
            if (fighterReactionController != null)
            {
                fighterReactionController.PlayFailure();
            }
            return;
        }

        _lastAnimatedBatch = SentenceVerificationBatch.Success(accepted, sentenceCompleted);
        if (rejected.Count > 0)
        {
            _lastAnimatedBatch.rejectedCharacters.AddRange(rejected);
        }

        if (fighterReactionController != null)
        {
            fighterReactionController.PlayBatch(_lastAnimatedBatch);
        }
        else
        {
            RevealAcceptedImmediately(accepted);
            CompleteSentenceSwitchIfNeeded(sentenceCompleted);
        }
    }

    private void HandleCharacterHitCompleted(SentenceCharacterView character)
    {
        if (character == null || verifiedTextLayout2Controller == null)
        {
            return;
        }

        verifiedTextLayout2Controller.RevealCharacter(character.ArticleIndex);
    }

    private void HandleBatchFinished(SentenceVerificationBatch batch)
    {
        if (batch == null || batch != _lastAnimatedBatch)
        {
            return;
        }

        CompleteSentenceSwitchIfNeeded(batch.isSentenceCompleted);
        _lastAnimatedBatch = null;
    }

    private void RevealAcceptedImmediately(IList<SentenceCharacterView> accepted)
    {
        for (int i = 0; i < accepted.Count; i++)
        {
            SentenceCharacterView character = accepted[i];
            if (character != null && verifiedTextLayout2Controller != null)
            {
                verifiedTextLayout2Controller.RevealCharacter(character.ArticleIndex);
            }
        }
    }

    private void CompleteSentenceSwitchIfNeeded(bool sentenceCompleted)
    {
        if (!sentenceCompleted || practiceController == null || currentSentenceDisplay == null)
        {
            BindPointerToFirstCharacter();
            return;
        }

        ArticleData article = practiceController.CurrentArticleData;
        if (article != null && practiceController.CurrentSentenceIndex < article.Sentences.Count)
        {
            currentSentenceDisplay.LoadSentence(article, practiceController.CurrentSentenceIndex);
            BindPointerToFirstCharacter();
        }
    }

    private void BindPointerToFirstCharacter()
    {
        if (typingPositionPointer == null || currentSentenceDisplay == null)
        {
            return;
        }

        typingPositionPointer.BindToCharacter(currentSentenceDisplay.FirstTypeableCharacter);
    }
}
