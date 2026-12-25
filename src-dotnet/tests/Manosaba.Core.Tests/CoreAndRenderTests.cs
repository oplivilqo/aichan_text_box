using System.Text.Json;
using Manosaba.Core.Contracts;
using Manosaba.Core.Models;
using Manosaba.Core.Services;
using Manosaba.Rendering;
using Xunit;

namespace Manosaba.Core.Tests;

public sealed class CoreAndRenderTests
{
    [Fact]
    public void DefaultSettings_DisablesBackgroundRotation()
    {
        var settings = new AppSettings();
        Assert.False(settings.BackgroundRotationEnabled);
    }

    [Fact]
    public void SingleExpressionCharacter_DoesNotSupportSentimentMatching()
    {
        var single = new CharacterProfile
        {
            Id = "aichan",
            FullName = "AI娘",
            Expressions = [new ExpressionEntry { Index = 1, ImagePath = "1.webp", EmotionTag = "喜悦" }]
        };

        Assert.False(single.SupportsSentimentMatching);
    }

    [Fact]
    public void SentimentMatchLabel_HandlesExactWrappedAndThinkBlockOutput()
    {
        var candidates = new[] { "平静", "喜悦", "悲伤", "愤怒" };
        Assert.Equal("喜悦", OpenAiSentimentAnalyzer.MatchLabel("喜悦", candidates));
        Assert.Equal("愤怒", OpenAiSentimentAnalyzer.MatchLabel("情绪是：愤怒。", candidates));
        Assert.Equal("愤怒", OpenAiSentimentAnalyzer.MatchLabel("<think>不是悲伤，也不是喜悦，应该是愤怒</think>\n愤怒", candidates));
        Assert.Null(OpenAiSentimentAnalyzer.MatchLabel("未知情绪", candidates));
    }

    [Fact]
    public void Repository_PreservesExactMultiColorNameSegmentsFromMetaYml()
    {
        var assets = AssetPathResolver.FindAssetsDirectory(AppContext.BaseDirectory);
        var repo = new CharacterRepository(assets);
        var gemini = repo.LoadAllCharacters().FirstOrDefault(c => c.Id == "gemini");

        Assert.NotNull(gemini);
        Assert.Equal(3, gemini!.NameSegments.Count);
        Assert.Equal("G", gemini.NameSegments[0].Text);
        Assert.Equal(132f, gemini.NameSegments[0].FontSize);
        Assert.Equal(2, gemini.NameSegments[0].FontColorsHex?.Count);
    }

    [Fact]
    public void RepositoryAndRenderer_LoadRealAssetsAndRenderPng()
    {
        var assets = AssetPathResolver.FindAssetsDirectory(AppContext.BaseDirectory);
        var repo = new CharacterRepository(assets);
        var controller = new AppController(repo);

        Assert.NotEmpty(controller.Characters);
        Assert.NotEmpty(controller.Backgrounds);

        using var renderer = new SkiaTextboxRenderer();
        var req = controller.BuildPreviewRequest("测试【渲染】输出");
        var png = renderer.RenderToPngBytes(req, maxOutputWidth: 960);

        Assert.True(png.Length > 1000);
        // PNG 文件头魔数校验
        Assert.Equal(0x89, png[0]);
        Assert.Equal(0x50, png[1]);
        Assert.Equal(0x4E, png[2]);
        Assert.Equal(0x47, png[3]);
    }

    [Fact]
    public async Task CommandRouter_HandlesPluginCommandsCleanly()
    {
        var assets = AssetPathResolver.FindAssetsDirectory(AppContext.BaseDirectory);
        var repo = new CharacterRepository(assets);
        var controller = new AppController(repo);
        var router = new CommandRouter(controller);

        static Dictionary<string, JsonElement> JsonParams(object obj) =>
            JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(JsonSerializer.Serialize(obj))!;

        var r1 = await router.ExecuteAsync(new PluginCommandRequest("set_enabled", JsonParams(new { enabled = false })));
        Assert.True(r1.Success);
        Assert.False(controller.Settings.GlobalEnabled);

        var r2 = await router.ExecuteAsync(new PluginCommandRequest("set_sentiment", JsonParams(new { enabled = true })));
        Assert.True(r2.Success);
        Assert.True(controller.Settings.SentimentMatchingEnabled);

        var r3 = await router.ExecuteAsync(new PluginCommandRequest("set_expr_rotation", JsonParams(new { enabled = false })));
        Assert.True(r3.Success);
        Assert.False(controller.Settings.ExpressionRotationEnabled);

        var r4 = await router.ExecuteAsync(new PluginCommandRequest("set_background", JsonParams(new { number = 2 })));
        Assert.True(r4.Success);
        Assert.Equal(1, controller.Settings.SelectedBackgroundIndex);

        var r5 = await router.ExecuteAsync(new PluginCommandRequest("get_status"));
        Assert.True(r5.Success);
        Assert.NotNull(r5.Data);
    }

    [Fact]
    public void StylesAndDefaultFontSize_LoadAllStylesAndDefault152()
    {
        var assets = AssetPathResolver.FindAssetsDirectory(AppContext.BaseDirectory);
        var repo = new CharacterRepository(assets);
        var controller = new AppController(repo);

        Assert.Equal(152f, controller.Settings.FontSize);
        Assert.Single(controller.Styles);
        Assert.True(controller.Styles.ContainsKey("default"));

        using var renderer = new SkiaTextboxRenderer();
        var req = controller.BuildPreviewRequest("请输入文本[测试] 😀🔥");
        Assert.Equal(152f, req.FontSize);

        var png = renderer.RenderToPngBytes(req, maxOutputWidth: 960);
        Assert.True(png.Length > 1000);
    }

    [Fact]
    public void NameSegmentFormatter_FollowsExactCharacterCountAndFirstCharColorRules()
    {
        var s2 = NameSegmentFormatter.BuildDefaultSegments("雪莉", "#89B1FB");
        Assert.Equal([136f, 116f], s2.Select(x => x.FontSize).ToArray());
        Assert.Equal("#89B1FB", s2[0].FontColorHex);
        Assert.Null(s2[1].FontColorHex);

        var s3 = NameSegmentFormatter.BuildDefaultSegments("橘雪莉", "#89B1FB");
        Assert.Equal([136f, 116f, 76f], s3.Select(x => x.FontSize).ToArray());
        Assert.Equal("#89B1FB", s3[0].FontColorHex);
        Assert.All(s3.Skip(1), seg => Assert.Null(seg.FontColorHex));

        var s4 = NameSegmentFormatter.BuildDefaultSegments("樱羽艾玛", "#FD91AF");
        Assert.Equal([136f, 76f, 116f, 76f], s4.Select(x => x.FontSize).ToArray());
        Assert.Equal("#FD91AF", s4[0].FontColorHex);
        Assert.All(s4.Skip(1), seg => Assert.Null(seg.FontColorHex));

        var s5 = NameSegmentFormatter.BuildDefaultSegments("冰上梅露露", "#E3B9AF");
        Assert.Equal([136f, 76f, 116f, 76f, 76f], s5.Select(x => x.FontSize).ToArray());
        Assert.Equal("#E3B9AF", s5[0].FontColorHex);
        Assert.All(s5.Skip(1), seg => Assert.Null(seg.FontColorHex));

        var en = NameSegmentFormatter.BuildDefaultSegments("DeepSeek", "#4D6BFE");
        Assert.Equal(2, en.Count);
        Assert.Equal("D", en[0].Text);
        Assert.Equal("#4D6BFE", en[0].FontColorHex);
        Assert.Equal("eepSeek", en[1].Text);
        Assert.Null(en[1].FontColorHex);
    }

    [Fact]
    public void AiChanEightCharacters_AllLoadAndRenderCleanly()
    {
        var assets = AssetPathResolver.FindAssetsDirectory(AppContext.BaseDirectory);
        var repo = new CharacterRepository(assets);
        var controller = new AppController(repo);
        using var renderer = new SkiaTextboxRenderer();

        var ids = new[] { "claude", "deepseek", "gemini", "gpt", "kimi", "qwen", "glm", "doubao" };
        var dumpDir = Environment.GetEnvironmentVariable("MANOSABA_PREVIEW_DUMP");
        if (!string.IsNullOrWhiteSpace(dumpDir)) Directory.CreateDirectory(dumpDir);

        foreach (var id in ids)
        {
            Assert.True(controller.SelectCharacter(id), $"缺少角色 {id}");
            var ch = controller.CurrentCharacter!;
            if (id == "doubao")
            {
                Assert.Single(ch.Expressions);
                Assert.False(ch.SupportsSentimentMatching);
            }
            else
            {
                Assert.True(ch.Expressions.Count >= 10, $"{id} 表情数量不足: {ch.Expressions.Count}");
                Assert.True(ch.SupportsSentimentMatching);
            }

            var req = controller.BuildPreviewRequest($"你好，我是[{ch.FullName}]！");
            var png = renderer.RenderToPngBytes(req, maxOutputWidth: 1280);
            Assert.True(png.Length > 1000);
            if (!string.IsNullOrWhiteSpace(dumpDir))
            {
                File.WriteAllBytes(Path.Combine(dumpDir, $"{id}.png"), png);
            }
        }
    }

    [Fact]
    public void ClipboardTextNormalizer_ReplacesImageBetweenTextWithNewline()
    {
        var html = "<!--StartFragment--><div>第一段文字<img src=\"file:///C:/a.png\" />第二段文字</div><!--EndFragment-->";
        var normalized = ClipboardTextNormalizer.Normalize("第一段文字第二段文字", html);
        Assert.Equal("第一段文字\n第二段文字", normalized);

        var imageOnlyHtml = "<!--StartFragment--><img src=\"file:///C:/a.png\" /><!--EndFragment-->";
        Assert.Equal(string.Empty, ClipboardTextNormalizer.Normalize(string.Empty, imageOnlyHtml));

        var objReplacement = ClipboardTextNormalizer.Normalize("上句\uFFFC下句", null);
        Assert.Equal("上句\n下句", objReplacement);
    }

    [Fact]
    public void CharacterRepository_ImportAndSave_RoundTripsCropStretchAndOptionalDefaults()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "manosaba_test_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(tempRoot);
            var dummyImg = Path.Combine(tempRoot, "source.png");
            File.WriteAllBytes(dummyImg, [0x89, 0x50, 0x4E, 0x47]);

            var repo = new CharacterRepository(tempRoot);
            var saved = repo.ImportAndSaveCharacter(new CharacterProfile
            {
                Id = "aichan",
                FullName = "AI娘",
                NameColorHex = null, // 默认不选
                OffsetX = -50,
                OffsetY = 120,
                ScaleX = 0.8f,
                ScaleY = 1.1f,
                Crop = new CropRect { X = 10, Y = 20, Width = 300, Height = 400 },
                Expressions =
                [
                    new ExpressionEntry { Index = 1, ImagePath = dummyImg, EmotionTag = "喜悦" } // 单图应自动清空情绪
                ]
            });

            Assert.Null(saved.NameColorHex);
            Assert.Single(saved.Expressions);
            Assert.Null(saved.Expressions[0].EmotionTag);
            Assert.False(saved.SupportsSentimentMatching);

            var reloaded = repo.LoadAllCharacters().Single(c => c.Id == "aichan");
            Assert.Equal("AI娘", reloaded.FullName);
            Assert.Equal(0.8f, reloaded.ScaleX);
            Assert.Equal(1.1f, reloaded.ScaleY);
            Assert.NotNull(reloaded.Crop);
            Assert.Equal(300f, reloaded.Crop!.Width);
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public async Task Gemini_AccentColorCursor_RotatesPerBracketSpanAcrossMessages()
    {
        var assets = AssetPathResolver.FindAssetsDirectory(AppContext.BaseDirectory);
        var repo = new CharacterRepository(assets);
        var controller = new AppController(repo);
        controller.SelectCharacter("gemini");

        Assert.Equal(4, controller.CurrentCharacter?.AccentColorsHex?.Count);
        Assert.Equal(0, controller.AccentColorCursor);

        // 第 1 条消息含 2 个括号段：起始 0（红）、第 2 段 1（黄），发完游标推进到 2（紫）
        var (r1, _) = await controller.PrepareSendRequestAsync("我是【红色】也是[黄色]");
        Assert.Equal(0, r1.AccentColorStartIndex);
        Assert.Equal(2, controller.AccentColorCursor);

        // 第 2 条消息含 1 个括号段：起始 2（紫），发完游标推进到 3（蓝）
        var (r2, _) = await controller.PrepareSendRequestAsync("这次是【紫色】");
        Assert.Equal(2, r2.AccentColorStartIndex);
        Assert.Equal(3, controller.AccentColorCursor);

        // 第 3 条消息含 1 个括号段：起始 3（蓝），发完回绕到 0（红）
        var (r3, _) = await controller.PrepareSendRequestAsync("然后是[蓝色]");
        Assert.Equal(3, r3.AccentColorStartIndex);
        Assert.Equal(0, controller.AccentColorCursor);
    }

    [Fact]
    public void DialogueTextSplitter_SplitsByBlankLineNewlinePunctuationAndProtectsBrackets()
    {
        // 1. 显式空行直接分泡
        var s1 = DialogueTextSplitter.Split("第一段简短台词。\n\n第二段继续[强调]！");
        Assert.False(s1.ExceededMaxBubbles);
        Assert.Equal(2, s1.Segments.Count);
        Assert.Equal("第一段简短台词。", s1.Segments[0]);
        Assert.Equal("第二段继续[强调]！", s1.Segments[1]);

        // 2. 超过 42 字时优先回退到换行符 \n（最高优先级强分界）
        var s2 = DialogueTextSplitter.Split("这是一段二十五个字左右的前半句台词没有句号\n这是第二行同样很长很长很长很长用来触发溢出分段的台词内容");
        Assert.False(s2.ExceededMaxBubbles);
        Assert.Equal(2, s2.Segments.Count);
        Assert.Equal("这是一段二十五个字左右的前半句台词没有句号", s2.Segments[0]);

        // 3. 无换行时回退到强句尾标点，且绝不劈开 [强调] 括号
        var s3 = DialogueTextSplitter.Split("今天天气真不错呀，阳光洒在教室课桌上！接下来我们一起去天台看看[蓝天白云和微风]好不好呢？");
        Assert.False(s3.ExceededMaxBubbles);
        Assert.Equal(2, s3.Segments.Count);
        Assert.EndsWith("！", s3.Segments[0]);
        Assert.Contains("[蓝天白云和微风]", s3.Segments[1]);

        // 4. 超过最大气泡上限时标记 ExceededMaxBubbles 以便 Bot 降级发纯文本
        var essay = string.Join("。", Enumerable.Repeat("这是一句用来测试超长文章防刷屏降级机制的完整句子", 10));
        var s4 = DialogueTextSplitter.Split(essay, maxBubbles: 3);
        Assert.True(s4.ExceededMaxBubbles);
    }

    [Fact]
    public void PickExpressionByEmotion_Supports10Emotions_ShuffleBagNoRepeat_AndLegacyFallback()
    {
        var assets = AssetPathResolver.FindAssetsDirectory(AppContext.BaseDirectory);
        var repo = new CharacterRepository(assets);
        var controller = new AppController(repo, random: new Random(42));

        Assert.True(controller.SelectCharacter("gemini"));
        var gemini = controller.CurrentCharacter!;
        var tenEmotions = new[] { "平静", "开心", "喜爱", "调皮", "害羞", "无语", "生气", "困惑", "惊讶", "悲伤" };
        foreach (var emo in tenEmotions)
        {
            var picked = controller.PickExpressionByEmotion(gemini, emo);
            Assert.NotNull(picked);
            Assert.Equal(emo, picked!.EmotionTag);
        }

        // 洗牌袋测试（从满袋开始）：Gemini 的「开心」有 8 张差分，连抽 16 次应覆盖两轮全集且相邻两次绝不撞脸
        var deckController = new AppController(repo, random: new Random(42));
        Assert.True(deckController.SelectCharacter("gemini"));
        var picks = new List<int>();
        for (var i = 0; i < 16; i++)
        {
            var e = deckController.PickExpressionByEmotion(deckController.CurrentCharacter!, "开心");
            Assert.NotNull(e);
            picks.Add(e!.Index);
        }
        Assert.Equal(8, picks.Take(8).Distinct().Count());
        Assert.Equal(8, picks.Skip(8).Take(8).Distinct().Count());
        for (var i = 1; i < picks.Count; i++)
        {
            Assert.NotEqual(picks[i - 1], picks[i]);
        }

        // 旧 7 情绪角色（尚未扩充 56 差分）收到新 3 情绪时应优雅语义回退，不返回 null
        Assert.True(controller.SelectCharacter("claude"));
        var claude = controller.CurrentCharacter!;
        Assert.NotNull(controller.PickExpressionByEmotion(claude, "调皮"));
        Assert.NotNull(controller.PickExpressionByEmotion(claude, "害羞"));
        Assert.NotNull(controller.PickExpressionByEmotion(claude, "生气"));
    }

    [Fact]
    public void KaomojiAndUnicodeSymbols_RenderCleanlyWithFontFallback()
    {
        var assets = AssetPathResolver.FindAssetsDirectory(AppContext.BaseDirectory);
        var repo = new CharacterRepository(assets);
        var controller = new AppController(repo);
        using var renderer = new SkiaTextboxRenderer();

        Assert.True(controller.SelectCharacter("gemini"));
        var req = controller.BuildPreviewRequest("加油！[(ง •̀_•́)ง] 喵喵 ฅ(°ω°ฅ)\n✧(◍•ᴗ•◍)✧ (ﾉ◕ヮ◕)ﾉ*:･ﾟ✧");
        var png = renderer.RenderToPngBytes(req, maxOutputWidth: 1280);
        Assert.True(png.Length > 5000);

        var dumpDir = Environment.GetEnvironmentVariable("MANOSABA_PREVIEW_DUMP");
        if (!string.IsNullOrWhiteSpace(dumpDir))
        {
            Directory.CreateDirectory(dumpDir);
            File.WriteAllBytes(Path.Combine(dumpDir, "kaomoji_verify.png"), png);
        }
    }

    [Fact]
    public void BoxDrawingAsciiArt_StaysIntactAndRendersAligned()
    {
        var art = "          ╭── 咻！──╮\n"
                + "        ╱           ╲\n"
                + "      (   ฅ(°ω°ฅ) 翻！ )\n"
                + "        ╲           ╱\n"
                + "          ╰─ 落地！─╯";

        // 1. 分句器不得把 5 行框线字符画劈成多段，也不得删掉首行相对缩进
        var split = DialogueTextSplitter.Split(art);
        Assert.False(split.ExceededMaxBubbles);
        Assert.Single(split.Segments);
        Assert.StartsWith("    ╭── 咻！──╮", split.Segments[0]);

        // 2. 渲染器按等宽网格完整居中绘制
        var assets = AssetPathResolver.FindAssetsDirectory(AppContext.BaseDirectory);
        var repo = new CharacterRepository(assets);
        var controller = new AppController(repo);
        using var renderer = new SkiaTextboxRenderer();

        Assert.True(controller.SelectCharacter("gemini"));
        var req = controller.BuildPreviewRequest(split.Segments[0]);
        var png = renderer.RenderToPngBytes(req, maxOutputWidth: 1280);
        Assert.True(png.Length > 5000);

        var dumpDir = Environment.GetEnvironmentVariable("MANOSABA_PREVIEW_DUMP");
        if (!string.IsNullOrWhiteSpace(dumpDir))
        {
            Directory.CreateDirectory(dumpDir);
            File.WriteAllBytes(Path.Combine(dumpDir, "box_art_verify.png"), png);
        }
    }
}
