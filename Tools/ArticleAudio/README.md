# Crazy Keyboard 2.0 逐句多配音音频工作流

## 目录约定

服务器目录或 Unity 项目的 `Assets/StreamingAssets/ArticleAudio/` 下，每篇文章使用：

```text
{articleId}/
├── audio-catalog.json
├── narrator/
│   ├── manifest.json
│   ├── sentence_0000.mp3  # 标题、作者、朝代
│   └── sentence_0001.mp3  # 正文第 1 句
└── narrator_other/
    ├── manifest.json
    └── sentence_0000.mp3
```

开发阶段建议直接生成到项目内：

```bash
python3 Tools/ArticleAudio/generate_article_audio.py \
  Assets/Data/Articles/Json/your_article.json \
  --output Assets/StreamingAssets/ArticleAudio \
  --voice narrator=S_5OtmmCCg2
```

然后在 `SentenceFocusAudioController` 中设置：

```text
Audio Source Mode = ProjectLocal
Local Audio Root = ArticleAudio
```

`Local Audio Root` 是相对于 `Assets/StreamingAssets/` 的目录。当前场景已经默认设置为这两个值。

客户端只按文件是否存在判断缓存，不比较文件内容、文章哈希或音色版本。

音频编号规则：`sentence_0000.mp3` 是文章元数据开场音频，内容为“标题、作者、朝代”；正文第 0 句从 `sentence_0001.mp3` 开始，正文第 N 句对应音频索引 N+1。游戏启动时播放索引 0，正文句子验证完成后由 ForwardStrike 将下一条音频索引加入队列。

## 火山引擎 V3 与声音复刻 2.0

脚本使用：

```text
接口：https://openspeech.bytedance.com/api/v3/tts/unidirectional
资源：seed-icl-2.0
音色示例：S_5OtmmCCg2
格式：mp3（默认）
```

### 新版控制台 API Key

```bash
export VOLCENGINE_API_KEY="你的 API Key"
```

### 旧版控制台 App ID + Access Key

```bash
export VOLCENGINE_APP_ID="你的 App ID"
export VOLCENGINE_ACCESS_KEY="你的 Access Key"
```

旧脚本使用的 `VOLCENGINE_ACCESS_TOKEN` 仍可作为兼容别名使用：

```bash
export VOLCENGINE_ACCESS_TOKEN="你的 Access Token"
```

凭证只从环境变量读取，不写入项目或 Git。不要把 API Key、Access Key 或 Access Token 发送到聊天中；如果曾经泄露，应在火山引擎控制台立即禁用并重新创建。

### 生成多配音

```bash
python3 Tools/ArticleAudio/generate_article_audio.py \
  Assets/Data/Articles/Json/your_article.json \
  --output Assets/StreamingAssets/ArticleAudio \
  --voice narrator=S_5OtmmCCg2 \
  --voice narrator_other=另一个音色ID
```

也可以显式选择旧版控制台鉴权：

```bash
python3 Tools/ArticleAudio/generate_article_audio.py \
  Assets/Data/Articles/Json/your_article.json \
  --output Assets/StreamingAssets/ArticleAudio \
  --voice narrator=S_5OtmmCCg2 \
  --auth-mode app-access-key
```

默认使用 `mp3`，可选 `ogg_opus` 或 `pcm`：

```bash
--encoding mp3
--sample-rate 24000
--speech-rate 0
```

再次运行时，只要目标音频文件存在就跳过；不存在才调用火山引擎生成。脚本会为每个配音写入 `manifest.json`，并写入文章级 `audio-catalog.json`。

## 无网络预览

确认 JSON 分句和输出目录结构时，可以先运行：

```bash
python3 Tools/ArticleAudio/generate_article_audio.py \
  Assets/Data/Articles/Json/your_article.json \
  --output /tmp/ck2-audio-preview \
  --voice narrator=S_5OtmmCCg2 \
  --dry-run
```

## Unity 服务器地址

后期搭建服务器后，在 Unity 的 `SentenceFocusAudioController` 中切换：

```text
Audio Source Mode = Server
Audio Base Url = https://your-server.example/audio/articles
```

运行时请求：

```text
{baseUrl}/{articleId}/audio-catalog.json
{baseUrl}/{articleId}/{voiceId}/manifest.json
{baseUrl}/{articleId}/{voiceId}/{audioFile}
```
