using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class SentenceFocusJudgeController : MonoBehaviour
{
    [SerializeField] private SentenceFocusCurrentSentenceController currentSentenceController;
    [SerializeField] private JudgeDifficulty difficulty = JudgeDifficulty.Normal;

    private readonly Dictionary<int, HashSet<int>> _verifiedBySentence = new Dictionary<int, HashSet<int>>();
    private readonly HashSet<int> _verifiedIndices = new HashSet<int>();
    private int _logicalSentenceIndex = -1;

    public event Action<JudgeBatchResult, bool, bool> BatchJudged;
    public IReadOnlyCollection<int> VerifiedIndices => _verifiedIndices;
    public int LogicalSentenceIndex => _logicalSentenceIndex;

    public bool TryGetCurrentTargetArticleIndex(out int articleIndex)
    {
        EnsureLogicalSentenceInitialized();
        List<JudgeTargetCharacter> targets = BuildRemainingTargets();
        if (targets.Count > 0)
        {
            articleIndex = targets[0].articleIndex;
            return true;
        }

        articleIndex = -1;
        return false;
    }

    public JudgeBatchResult SubmitPinyin(string submittedPinyin)
    {
        return SubmitPinyin(submittedPinyin, false);
    }

    public JudgeBatchResult SubmitPinyin(string submittedPinyin, bool attackAlreadyPlayed)
    {
        EnsureLogicalSentenceInitialized();
        List<JudgeTargetCharacter> targets = BuildRemainingTargets();
        JudgeBatchResult result = JudgeEngine.ValidateBatch(submittedPinyin, targets, difficulty);
        result.sentenceIndex = _logicalSentenceIndex;

        if (result.characterResults != null)
        {
            for (int i = 0; i < result.characterResults.Count; i++)
            {
                JudgeCharacterResult characterResult = result.characterResults[i];
                if (!IsAccepted(characterResult))
                {
                    break;
                }

                CurrentVerifiedSet().Add(characterResult.articleIndex);
                _verifiedIndices.Add(characterResult.articleIndex);
            }
        }

        bool sentenceCompleted = AllLogicalSentenceCharactersVerified();
        SentenceFocusDataFlowLogger.LogJudge(
            "RESULT sentence=" + _logicalSentenceIndex +
            " pinyin=" + submittedPinyin +
            " resultCount=" + (result.characterResults != null ? result.characterResults.Count : 0) +
            " verified=" + string.Join(",", _verifiedIndices) +
            " sentenceCompleted=" + sentenceCompleted +
            " attackAlreadyPlayed=" + attackAlreadyPlayed);

        BatchJudged?.Invoke(result, sentenceCompleted, attackAlreadyPlayed);

        if (sentenceCompleted)
        {
            AdvanceLogicalSentence();
        }

        return result;
    }

    public void ResetCurrentSentenceProgress()
    {
        if (currentSentenceController == null)
        {
            return;
        }

        _logicalSentenceIndex = currentSentenceController.SentenceIndex;
        RestoreVerifiedIndicesForLogicalSentence();
    }

    public void LoadSentence(int sentenceIndex)
    {
        _logicalSentenceIndex = sentenceIndex;
        RestoreVerifiedIndicesForLogicalSentence();
        if (currentSentenceController != null && currentSentenceController.ArticleData != null)
        {
            currentSentenceController.LoadSentence(currentSentenceController.ArticleData, sentenceIndex);
        }
    }

    private static bool IsAccepted(JudgeCharacterResult characterResult)
    {
        return characterResult != null &&
            (characterResult.verdict == JudgeVerdict.PASS || characterResult.verdict == JudgeVerdict.FUZZY_PASS);
    }

    private void EnsureLogicalSentenceInitialized()
    {
        if (_logicalSentenceIndex < 0 && currentSentenceController != null)
        {
            _logicalSentenceIndex = currentSentenceController.SentenceIndex;
            RestoreVerifiedIndicesForLogicalSentence();
        }
    }

    private HashSet<int> CurrentVerifiedSet()
    {
        if (!_verifiedBySentence.TryGetValue(_logicalSentenceIndex, out HashSet<int> verified))
        {
            verified = new HashSet<int>();
            _verifiedBySentence[_logicalSentenceIndex] = verified;
        }

        return verified;
    }

    private void RestoreVerifiedIndicesForLogicalSentence()
    {
        _verifiedIndices.Clear();
        _verifiedIndices.UnionWith(CurrentVerifiedSet());
    }

    private List<JudgeTargetCharacter> BuildRemainingTargets()
    {
        List<JudgeTargetCharacter> targets = new List<JudgeTargetCharacter>();
        if (currentSentenceController == null || currentSentenceController.ArticleData == null ||
            !currentSentenceController.ArticleData.TryGetSentence(_logicalSentenceIndex, out SentenceFocusSentenceRange sentence))
        {
            return targets;
        }

        IReadOnlyList<SentenceFocusContentUnit> units = currentSentenceController.ArticleData.ContentUnits;
        HashSet<int> verified = CurrentVerifiedSet();
        for (int i = 0; i < units.Count; i++)
        {
            SentenceFocusContentUnit unit = units[i];
            if (unit == null || !unit.isTypeable ||
                unit.articleIndex < sentence.startArticleIndex || unit.articleIndex > sentence.endArticleIndex ||
                verified.Contains(unit.articleIndex))
            {
                continue;
            }

            targets.Add(new JudgeTargetCharacter(unit.text, unit.standardPinyin, unit.articleIndex));
        }

        return targets;
    }

    private bool AllLogicalSentenceCharactersVerified()
    {
        if (currentSentenceController == null || currentSentenceController.ArticleData == null ||
            !currentSentenceController.ArticleData.TryGetSentence(_logicalSentenceIndex, out SentenceFocusSentenceRange sentence))
        {
            return false;
        }

        IReadOnlyList<SentenceFocusContentUnit> units = currentSentenceController.ArticleData.ContentUnits;
        HashSet<int> verified = CurrentVerifiedSet();
        int typeableCount = 0;
        for (int i = 0; i < units.Count; i++)
        {
            SentenceFocusContentUnit unit = units[i];
            if (unit == null || !unit.isTypeable ||
                unit.articleIndex < sentence.startArticleIndex || unit.articleIndex > sentence.endArticleIndex)
            {
                continue;
            }

            typeableCount++;
            if (!verified.Contains(unit.articleIndex))
            {
                return false;
            }
        }

        return typeableCount > 0;
    }

    private void AdvanceLogicalSentence()
    {
        if (currentSentenceController == null || currentSentenceController.ArticleData == null)
        {
            return;
        }

        int nextIndex = _logicalSentenceIndex + 1;
        if (nextIndex >= currentSentenceController.ArticleData.Sentences.Count)
        {
            _logicalSentenceIndex = -1;
            _verifiedIndices.Clear();
            return;
        }

        _logicalSentenceIndex = nextIndex;
        RestoreVerifiedIndicesForLogicalSentence();
        SentenceFocusDataFlowLogger.LogFlow("LOGICAL_SENTENCE_ADVANCE sentence=" + _logicalSentenceIndex);
    }
}
