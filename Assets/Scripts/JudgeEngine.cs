using System;
using System.Collections.Generic;
using System.Text;

/// <summary>
/// 由文章预处理层提供的单个目标字。
/// JudgeEngine 只读取这些已确定的数据，不负责汉字切分、标点过滤、拼音生成或多音字消歧。
/// </summary>
[Serializable]
public sealed class JudgeTargetCharacter
{
    /// <summary>目标汉字或词素文本，例如“静”。</summary>
    public string text;

    /// <summary>已由内容层标注的唯一标准拼音，例如“jing”。</summary>
    public string standardPinyin;

    /// <summary>该目标字在文章中的原始索引，由预处理层提供。</summary>
    public int articleIndex;

    public JudgeTargetCharacter()
    {
    }

    public JudgeTargetCharacter(string text, string standardPinyin, int articleIndex)
    {
        this.text = text;
        this.standardPinyin = standardPinyin;
        this.articleIndex = articleIndex;
    }
}

/// <summary>
/// 游戏难度只控制验证容错，不等同于文章内容难度。
/// Easy：音节模糊容错与编辑距离均开启；Normal：只开启编辑距离；Hard：仅标准化后的精确匹配。
/// </summary>
public enum JudgeDifficulty
{
    Easy = 1,
    Normal = 2,
    Hard = 3
}

/// <summary>与产品接口契约一致的逐字判定结果。</summary>
public enum JudgeVerdict
{
    PASS = 0,
    FUZZY_PASS = 1,
    FAIL = 2
}

/// <summary>
/// 单个目标字的判定明细。FUZZY_PASS 的 toleranceType 有值；PASS 与 FAIL 为 null。
/// </summary>
[Serializable]
public sealed class JudgeCharacterResult
{
    public string targetText;
    public string standardPinyin;
    public string userInput;
    public JudgeVerdict verdict;
    public string toleranceType;
    public int articleIndex;

    public JudgeCharacterResult(
        string targetText,
        string standardPinyin,
        string userInput,
        JudgeVerdict verdict,
        string toleranceType,
        int articleIndex)
    {
        this.targetText = targetText ?? string.Empty;
        this.standardPinyin = standardPinyin ?? string.Empty;
        this.userInput = userInput ?? string.Empty;
        this.verdict = verdict;
        this.toleranceType = toleranceType;
        this.articleIndex = articleIndex;
    }
}

/// <summary>供语音、动画、统计等外部模块消费的批次汇总；JudgeEngine 不广播事件、不调用这些模块。</summary>
[Serializable]
public sealed class JudgeBatchSummary
{
    public int passCount;
    public int fuzzyPassCount;
    public int failCount;
    public string readableText;
    public List<JudgeCharacterResult> failedCharacters;

    public JudgeBatchSummary()
    {
        readableText = string.Empty;
        failedCharacters = new List<JudgeCharacterResult>();
    }
}

/// <summary>
/// 一次提交的纯数据结果。unconsumedInput 表示本次验证停止后尚未消耗的输入；停止原因可能是目标列表已耗尽，
/// 也可能是某个目标验证失败。它不代表 JudgeEngine 将剩余输入归属到任何文章字。
/// </summary>
[Serializable]
public sealed class JudgeBatchResult
{
    public string batchId;
    /// <summary>本批次所属的逻辑句子索引；视觉句子尚未加载时仍可用于暂存和回放。</summary>
    public int sentenceIndex = -1;
    public long triggeredAtUnixMilliseconds;
    public List<JudgeCharacterResult> characterResults;
    public JudgeBatchSummary summary;
    public string unconsumedInput;

    public JudgeBatchResult()
    {
        batchId = Guid.NewGuid().ToString("N");
        triggeredAtUnixMilliseconds = GetUnixMilliseconds();
        characterResults = new List<JudgeCharacterResult>();
        summary = new JudgeBatchSummary();
        unconsumedInput = string.Empty;
    }

    private static long GetUnixMilliseconds()
    {
        DateTime epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        return (DateTime.UtcNow - epoch).Ticks / TimeSpan.TicksPerMillisecond;
    }
}

/// <summary>
/// 纯拼音批次验证器。
/// 
/// 它只做三件事：以预处理目标音节为锚点对齐本次提交字符串、按当前难度判断每个音节、输出逐字结果。
/// 它不监听键盘、保存输入缓冲、处理空格/回车、过滤文章标点、推进进度、管理 UI/语音/事件，也不持有文章状态。
/// 输入层可在每个有效按键后调用 ValidateBatch 预计算，并在空格/回车时直接复用最新结果。
/// </summary>
public static class JudgeEngine
{
    private const string ToleranceFlatRetroflex = "平翘舌";
    private const string ToleranceNasalFinal = "前后鼻音";
    private const string ToleranceInitialNl = "n/l 声母";
    private const string ToleranceEditDistance = "编辑距离";

    private static readonly object SimilarSyllableCacheLock = new object();
    private static readonly Dictionary<string, Dictionary<string, string>> SimilarSyllableCache =
        new Dictionary<string, Dictionary<string, string>>();

    /// <summary>
    /// 验证一次用户提交。
    /// submittedPinyin 是输入层收集的本次拼音；targets 是从当前文章进度起、连续且已完成预处理的目标字列表。
    /// 返回值只描述本次已消耗输入所对应的目标字。按顺序验证时，一旦某个目标失败，保留该失败结果并立即停止；后续目标不再验证，也不会生成通过结果。
    /// </summary>
    public static JudgeBatchResult ValidateBatch(
        string submittedPinyin,
        IReadOnlyList<JudgeTargetCharacter> targets,
        JudgeDifficulty difficulty)
    {
        JudgeBatchResult batch = new JudgeBatchResult();
        string normalizedInput = NormalizePinyin(submittedPinyin);
        if (normalizedInput.Length == 0 || targets == null || targets.Count == 0)
        {
            batch.unconsumedInput = normalizedInput;
            return batch;
        }

        int inputCursor = 0;
        for (int targetOffset = 0; targetOffset < targets.Count && inputCursor < normalizedInput.Length; targetOffset++)
        {
            JudgeTargetCharacter target = targets[targetOffset];
            if (target == null)
            {
                continue;
            }

            string normalizedTarget = NormalizePinyin(target.standardPinyin);
            // 文章预处理层本应排除标点；此处仅安全跳过异常的空拼音目标，不参与验证或结果统计。
            if (normalizedTarget.Length == 0)
            {
                continue;
            }

            CandidateMatch match = FindBestCandidate(
                normalizedInput,
                inputCursor,
                normalizedTarget,
                difficulty,
                targetOffset == targets.Count - 1);

            SentenceFocusDataFlowLogger.LogFlow(
                "JUDGE_TARGET targetIndex=" + target.articleIndex +
                " targetText=" + target.text +
                " targetPinyin=" + normalizedTarget +
                " inputCursor=" + inputCursor +
                " remainingInput=" + normalizedInput.Substring(inputCursor) +
                " selected=" + (match.isValid ? match.userInput : "<none>") +
                " verdict=" + (match.isValid ? match.verdict.ToString() : "FAIL") +
                " consumed=" + match.consumedLength +
                " rawDistance=" + (match.isValid
                    ? DamerauLevenshteinDistance(match.userInput, normalizedTarget).ToString()
                    : "-") +
                " normalizedDistance=" + (match.isValid
                    ? DamerauLevenshteinDistance(
                        NormalizeInitialUmlaut(match.userInput),
                        NormalizeInitialUmlaut(normalizedTarget)).ToString()
                    : "-"));

            if (match.isValid)
            {
                JudgeCharacterResult characterResult = new JudgeCharacterResult(
                    target.text,
                    normalizedTarget,
                    match.userInput,
                    match.verdict,
                    match.toleranceType,
                    target.articleIndex);
                AddResult(batch, characterResult);
                inputCursor += match.consumedLength;
                continue;
            }

            // 当前目标失败：保留失败前已经通过的结果，记录当前失败结果后立即停止。
            // 后续目标不再验证，因此不会出现前一个字失败、后一个字却 PASS 的情况。
            int remainingLength = normalizedInput.Length - inputCursor;
            int failureLength = Math.Min(normalizedTarget.Length, remainingLength);
            string failedInput = normalizedInput.Substring(inputCursor, failureLength);
            JudgeCharacterResult failure = new JudgeCharacterResult(
                target.text,
                normalizedTarget,
                failedInput,
                JudgeVerdict.FAIL,
                null,
                target.articleIndex);
            AddResult(batch, failure);
            inputCursor += failureLength;
            break;
        }

        if (inputCursor < normalizedInput.Length)
        {
            batch.unconsumedInput = normalizedInput.Substring(inputCursor);
        }

        return batch;
    }

    /// <summary>
    /// 层级 1：规范化拼音。始终生效：统一小写、去声调/声调数字、忽略空白与分隔符，并将 ü/u: 统一为 v。
    /// 此方法不负责文章或键盘标点处理；它只保证输入与目标拼音可以按相同规范比较。
    /// </summary>
    public static string NormalizePinyin(string pinyin)
    {
        if (string.IsNullOrEmpty(pinyin))
        {
            return string.Empty;
        }

        StringBuilder normalized = new StringBuilder(pinyin.Length);
        for (int i = 0; i < pinyin.Length; i++)
        {
            char source = char.ToLowerInvariant(pinyin[i]);
            if (source == ':')
            {
                // 常见键盘写法 u: 代表 ü，例如 lu: -> lv。
                if (normalized.Length > 0 && normalized[normalized.Length - 1] == 'u')
                {
                    normalized[normalized.Length - 1] = 'v';
                }

                continue;
            }

            char baseCharacter = NormalizePinyinCharacter(source);
            if (baseCharacter >= 'a' && baseCharacter <= 'z')
            {
                normalized.Append(baseCharacter);
            }
        }

        return normalized.ToString();
    }

    /// <summary>
    /// 层级 3：Damerau-Levenshtein 距离。距离为 1 时代表一次插入、删除、替换或相邻换位；距离大于 1 则不通过。
    /// </summary>
    public static int DamerauLevenshteinDistance(string source, string target)
    {
        source = source ?? string.Empty;
        target = target ?? string.Empty;

        int sourceLength = source.Length;
        int targetLength = target.Length;
        if (sourceLength == 0)
        {
            return targetLength;
        }

        if (targetLength == 0)
        {
            return sourceLength;
        }

        int[,] matrix = new int[sourceLength + 1, targetLength + 1];
        for (int i = 0; i <= sourceLength; i++)
        {
            matrix[i, 0] = i;
        }

        for (int j = 0; j <= targetLength; j++)
        {
            matrix[0, j] = j;
        }

        for (int i = 1; i <= sourceLength; i++)
        {
            for (int j = 1; j <= targetLength; j++)
            {
                int substitutionCost = source[i - 1] == target[j - 1] ? 0 : 1;
                int deletion = matrix[i - 1, j] + 1;
                int insertion = matrix[i, j - 1] + 1;
                int substitution = matrix[i - 1, j - 1] + substitutionCost;
                int value = Math.Min(Math.Min(deletion, insertion), substitution);

                if (i > 1 && j > 1 && source[i - 1] == target[j - 2] && source[i - 2] == target[j - 1])
                {
                    value = Math.Min(value, matrix[i - 2, j - 2] + 1);
                }

                matrix[i, j] = value;
            }
        }

        return matrix[sourceLength, targetLength];
    }

    private static void AddResult(JudgeBatchResult batch, JudgeCharacterResult characterResult)
    {
        batch.characterResults.Add(characterResult);
        if (characterResult.verdict == JudgeVerdict.PASS)
        {
            batch.summary.passCount++;
            batch.summary.readableText += characterResult.targetText;
            return;
        }

        if (characterResult.verdict == JudgeVerdict.FUZZY_PASS)
        {
            batch.summary.fuzzyPassCount++;
            batch.summary.readableText += characterResult.targetText;
            return;
        }

        batch.summary.failCount++;
        batch.summary.failedCharacters.Add(characterResult);
    }

    private static CandidateMatch FindBestCandidate(
        string input,
        int inputCursor,
        string targetPinyin,
        JudgeDifficulty difficulty,
        bool isLastProvidedTarget)
    {
        int remainingLength = input.Length - inputCursor;
        int minimumLength = Math.Max(1, targetPinyin.Length - 1);
        int maximumLength = Math.Min(remainingLength, targetPinyin.Length + 1);
        CandidateMatch best = CandidateMatch.Invalid;

        for (int candidateLength = minimumLength; candidateLength <= maximumLength; candidateLength++)
        {
            string candidate = input.Substring(inputCursor, candidateLength);
            CandidateMatch evaluated = EvaluateSyllable(candidate, targetPinyin, difficulty);
            SentenceFocusDataFlowLogger.LogFlow(
                "JUDGE_CANDIDATE target=" + targetPinyin +
                " candidate=" + candidate +
                " candidateLength=" + candidateLength +
                " rawDistance=" + DamerauLevenshteinDistance(candidate, targetPinyin) +
                " normalizedDistance=" + DamerauLevenshteinDistance(
                    NormalizeInitialUmlaut(candidate),
                    NormalizeInitialUmlaut(targetPinyin)) +
                " valid=" + evaluated.isValid +
                " verdict=" + (evaluated.isValid ? evaluated.verdict.ToString() : "FAIL") +
                " lastTarget=" + isLastProvidedTarget);
            if (!evaluated.isValid)
            {
                continue;
            }

            evaluated.consumedLength = candidateLength;
            evaluated.userInput = candidate;
            bool consumesAllInput = candidateLength == remainingLength;
            if (ShouldReplaceCandidate(best, evaluated, targetPinyin.Length, isLastProvidedTarget, consumesAllInput))
            {
                best = evaluated;
            }
        }

        return best;
    }

    private static bool ShouldReplaceCandidate(
        CandidateMatch currentBest,
        CandidateMatch candidate,
        int targetLength,
        bool isLastProvidedTarget,
        bool candidateConsumesAllInput)
    {
        if (!currentBest.isValid)
        {
            return true;
        }

        // 当调用方只提供到最后一个目标时，优先使用能完整消耗提交串的有效候选，
        // 使“qiann 对 qian”被识别为该字的距离 1 容错，而不是把末尾 n 静默遗留。
        if (isLastProvidedTarget && candidateConsumesAllInput && currentBest.consumedLength != candidate.consumedLength)
        {
            return true;
        }

        int candidateRank = GetVerdictRank(candidate.verdict);
        int bestRank = GetVerdictRank(currentBest.verdict);
        if (candidateRank != bestRank)
        {
            return candidateRank > bestRank;
        }

        int candidateLengthDifference = Math.Abs(candidate.consumedLength - targetLength);
        int bestLengthDifference = Math.Abs(currentBest.consumedLength - targetLength);
        if (candidateLengthDifference != bestLengthDifference)
        {
            return candidateLengthDifference < bestLengthDifference;
        }

        return candidate.consumedLength > currentBest.consumedLength;
    }

    private static int GetVerdictRank(JudgeVerdict verdict)
    {
        switch (verdict)
        {
            case JudgeVerdict.PASS:
                return 3;
            case JudgeVerdict.FUZZY_PASS:
                return 2;
            default:
                return 0;
        }
    }

    private static CandidateMatch EvaluateSyllable(string userSyllable, string targetSyllable, JudgeDifficulty difficulty)
    {
        // 先按原始拼音比较，避免前置容错字符阻止后续的 u/v 兼容处理。
        // 例如 gjuan 与 juan 的原始编辑距离为 1，应判定为 FUZZY_PASS。
        if (userSyllable == targetSyllable)
        {
            return CandidateMatch.Pass();
        }

        // 仅在一个待判定音节的开头识别 j/q/x/y + u/v 的 ü 规则，避免把 cjuang 这类手误中的内部 ju
        // 错当成一个合法的 j 初始音节并额外引入第二处差异。
        string comparableUser = NormalizeInitialUmlaut(userSyllable);
        string comparableTarget = NormalizeInitialUmlaut(targetSyllable);

        if (comparableUser == comparableTarget)
        {
            return CandidateMatch.Pass();
        }

        // 原始拼音距离放在兼容归一化之后，避免 jvan/juan 被误标为普通编辑距离容错。
        // 同时保证 gjuan/juan 这种前置插入仍可按原始距离 1 通过。
        if (difficulty != JudgeDifficulty.Hard &&
            DamerauLevenshteinDistance(userSyllable, targetSyllable) == 1)
        {
            return CandidateMatch.Fuzzy(ToleranceEditDistance);
        }

        if (difficulty == JudgeDifficulty.Easy)
        {
            string toleranceType;
            if (TryGetSyllableFuzzyTolerance(comparableUser, comparableTarget, out toleranceType))
            {
                return CandidateMatch.Fuzzy(toleranceType);
            }
        }

        if (difficulty != JudgeDifficulty.Hard && DamerauLevenshteinDistance(comparableUser, comparableTarget) == 1)
        {
            return CandidateMatch.Fuzzy(ToleranceEditDistance);
        }

        return CandidateMatch.Invalid;
    }

    private static string NormalizeInitialUmlaut(string syllable)
    {
        if (string.IsNullOrEmpty(syllable) || syllable.Length < 2)
        {
            return syllable ?? string.Empty;
        }

        char initial = syllable[0];
        char second = syllable[1];
        if ((initial == 'j' || initial == 'q' || initial == 'x' || initial == 'y') && (second == 'u' || second == 'v'))
        {
            return initial + "v" + syllable.Substring(2);
        }

        return syllable;
    }

    /// <summary>
    /// 层级 2：读取以目标音节为键缓存的相似音节哈希表，查询为 O(1)。
    /// 仅生成单一类型的音节模糊变体：平翘舌、前后鼻音或 n/l 声母，不把多种音系变化叠加为一次通过。
    /// </summary>
    private static bool TryGetSyllableFuzzyTolerance(string userSyllable, string targetSyllable, out string toleranceType)
    {
        Dictionary<string, string> variants = GetOrCreateSimilarSyllables(targetSyllable);
        return variants.TryGetValue(userSyllable, out toleranceType);
    }

    private static Dictionary<string, string> GetOrCreateSimilarSyllables(string normalizedTargetSyllable)
    {
        lock (SimilarSyllableCacheLock)
        {
            Dictionary<string, string> variants;
            if (SimilarSyllableCache.TryGetValue(normalizedTargetSyllable, out variants))
            {
                return variants;
            }

            variants = BuildSimilarSyllables(normalizedTargetSyllable);
            SimilarSyllableCache.Add(normalizedTargetSyllable, variants);
            return variants;
        }
    }

    private static Dictionary<string, string> BuildSimilarSyllables(string targetSyllable)
    {
        Dictionary<string, string> variants = new Dictionary<string, string>();
        SyllableParts parts = SplitSyllable(targetSyllable);
        if (parts.finalPart.Length == 0)
        {
            return variants;
        }

        string alternateInitial = GetEquivalentInitial(parts.initial);
        if (!string.IsNullOrEmpty(alternateInitial))
        {
            string type = (parts.initial == "n" || parts.initial == "l")
                ? ToleranceInitialNl
                : ToleranceFlatRetroflex;
            variants[alternateInitial + parts.finalPart] = type;
        }

        string alternateFinal = GetEquivalentNasalFinal(parts.finalPart);
        if (!string.IsNullOrEmpty(alternateFinal))
        {
            variants[parts.initial + alternateFinal] = ToleranceNasalFinal;
        }

        return variants;
    }

    private static string GetEquivalentInitial(string initial)
    {
        switch (initial)
        {
            case "z": return "zh";
            case "zh": return "z";
            case "c": return "ch";
            case "ch": return "c";
            case "s": return "sh";
            case "sh": return "s";
            case "n": return "l";
            case "l": return "n";
            default: return null;
        }
    }

    private static string GetEquivalentNasalFinal(string finalPart)
    {
        if (finalPart.EndsWith("ng", StringComparison.Ordinal))
        {
            return finalPart.Substring(0, finalPart.Length - 1);
        }

        if (finalPart.EndsWith("n", StringComparison.Ordinal))
        {
            return finalPart + "g";
        }

        return null;
    }

    private static SyllableParts SplitSyllable(string syllable)
    {
        string[] initials = { "zh", "ch", "sh", "b", "p", "m", "f", "d", "t", "n", "l", "g", "k", "h", "j", "q", "x", "r", "z", "c", "s", "y", "w" };
        for (int i = 0; i < initials.Length; i++)
        {
            string initial = initials[i];
            if (syllable.StartsWith(initial, StringComparison.Ordinal))
            {
                return new SyllableParts(initial, syllable.Substring(initial.Length));
            }
        }

        return new SyllableParts(string.Empty, syllable);
    }

    private static char NormalizePinyinCharacter(char source)
    {
        switch (source)
        {
            case 'ā': case 'á': case 'ǎ': case 'à': return 'a';
            case 'ē': case 'é': case 'ě': case 'è': case 'ê': return 'e';
            case 'ī': case 'í': case 'ǐ': case 'ì': return 'i';
            case 'ō': case 'ó': case 'ǒ': case 'ò': return 'o';
            case 'ū': case 'ú': case 'ǔ': case 'ù': return 'u';
            case 'ǖ': case 'ǘ': case 'ǚ': case 'ǜ': case 'ü': return 'v';
            case 'ń': case 'ň': case 'ǹ': return 'n';
            case 'ḿ': return 'm';
            default: return source;
        }
    }

    private struct SyllableParts
    {
        public readonly string initial;
        public readonly string finalPart;

        public SyllableParts(string initial, string finalPart)
        {
            this.initial = initial;
            this.finalPart = finalPart;
        }
    }

    private struct CandidateMatch
    {
        public static readonly CandidateMatch Invalid = new CandidateMatch
        {
            isValid = false,
            consumedLength = 0,
            userInput = string.Empty,
            verdict = JudgeVerdict.FAIL,
            toleranceType = null
        };

        public bool isValid;
        public int consumedLength;
        public string userInput;
        public JudgeVerdict verdict;
        public string toleranceType;

        public static CandidateMatch Pass()
        {
            return new CandidateMatch
            {
                isValid = true,
                verdict = JudgeVerdict.PASS,
                toleranceType = null
            };
        }

        public static CandidateMatch Fuzzy(string toleranceType)
        {
            return new CandidateMatch
            {
                isValid = true,
                verdict = JudgeVerdict.FUZZY_PASS,
                toleranceType = toleranceType
            };
        }
    }
}
