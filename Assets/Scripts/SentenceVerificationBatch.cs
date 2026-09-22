using System;
using System.Collections.Generic;

/// <summary>
/// 按句聚焦显示模式使用的验证结果批次。
/// 当前作为原型数据结构，后续可由 PracticeController 或 JudgeEngine 生成。
/// </summary>
[Serializable]
public sealed class SentenceVerificationBatch
{
    public bool isSuccess;
    public bool isSentenceCompleted;
    public List<SentenceCharacterView> acceptedCharacters = new List<SentenceCharacterView>();
    public List<SentenceCharacterView> rejectedCharacters = new List<SentenceCharacterView>();

    public int AcceptedCount => acceptedCharacters == null ? 0 : acceptedCharacters.Count;
    public int RejectedCount => rejectedCharacters == null ? 0 : rejectedCharacters.Count;

    public static SentenceVerificationBatch Success(
        IList<SentenceCharacterView> accepted,
        bool sentenceCompleted = false)
    {
        var batch = new SentenceVerificationBatch
        {
            isSuccess = true,
            isSentenceCompleted = sentenceCompleted
        };

        if (accepted != null)
        {
            batch.acceptedCharacters.AddRange(accepted);
        }

        return batch;
    }

    public static SentenceVerificationBatch Failure(
        IList<SentenceCharacterView> rejected)
    {
        var batch = new SentenceVerificationBatch
        {
            isSuccess = false,
            isSentenceCompleted = false
        };

        if (rejected != null)
        {
            batch.rejectedCharacters.AddRange(rejected);
        }

        return batch;
    }
}
