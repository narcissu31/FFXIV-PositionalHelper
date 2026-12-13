using System;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.Command;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;

namespace PositionalHelper;

public sealed class Plugin : IDalamudPlugin
{
    private const string CommandName = "/posh";

    // 蝰蛇基础连击链的技能 ID（取自实战日志里的 ACR 提交记录）。
    private const uint HuntersSting = 34608u;
    private const uint SwiftskinsSting = 34609u;
    private const uint FlankstingStrike = 34610u;
    private const uint FlanksbaneFang = 34611u;
    private const uint HindstingStrike = 34612u;
    private const uint HindsbaneFang = 34613u;

    /// <summary>站对后文字淡出时长（秒）。</summary>
    private const float FadeSeconds = 0.45f;

    /// <summary>同一需求重复播报的最小间隔（秒）。</summary>
    private const double SpeakCooldownSeconds = 3.0;

    private const uint SndAsync = 0x0001;
    private const uint SndNoDefault = 0x0002;
    private const uint SndFileName = 0x00020000;

    public static string Name => "Positional Helper";

    [PluginService]
    internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;

    [PluginService]
    internal static IObjectTable ObjectTable { get; private set; } = null!;

    [PluginService]
    internal static ITargetManager TargetManager { get; private set; } = null!;

    [PluginService]
    internal static ICommandManager CommandManager { get; private set; } = null!;

    [PluginService]
    internal static IKeyState KeyState { get; private set; } = null!;

    [PluginService]
    internal static IPluginLog Log { get; private set; } = null!;

    private readonly Configuration _config;
    private readonly PluginUi _ui;

    private IFontHandle? _bigFont;
    private float _fontSizeLoaded;

    private DateTime? _satisfiedSince;
    private bool _hotkeyWasDown;

    private PositionalRequirement _lastSpoken = PositionalRequirement.None;
    private DateTime _lastSpeakAt = DateTime.MinValue;

    public Plugin()
    {
        _config = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        _config.Initialize(PluginInterface);

        _ui = new PluginUi(_config);

        PluginInterface.UiBuilder.Draw += Draw;
        PluginInterface.UiBuilder.OpenConfigUi += ToggleConfig;
        PluginInterface.UiBuilder.OpenMainUi += ToggleConfig;

        CommandManager.AddHandler(CommandName, new CommandInfo(OnCommand)
        {
            HelpMessage = "打开/关闭身位提示设置窗口",
        });

        RebuildFontIfNeeded();
        Log.Information("[PositionalHelper] loaded v2.1.1");
    }

    public void Dispose()
    {
        PluginInterface.UiBuilder.Draw -= Draw;
        PluginInterface.UiBuilder.OpenConfigUi -= ToggleConfig;
        PluginInterface.UiBuilder.OpenMainUi -= ToggleConfig;
        CommandManager.RemoveHandler(CommandName);
        _bigFont?.Dispose();
        _ui.Dispose();
    }

    private void ToggleConfig() => _ui.Visible = !_ui.Visible;

    private void OnCommand(string command, string args) => _ui.Visible = true;

    private void Draw()
    {
        _ui.Draw();
        PollHotkey();

        if (!_config.Enabled)
        {
            return;
        }

        if (ObjectTable.LocalPlayer is not { } player)
        {
            return;
        }

        if (TargetManager.Target is not { } target)
        {
            return;
        }

        if (!target.IsTargetable || target.ObjectKind != ObjectKind.BattleNpc)
        {
            return;
        }

        if (_config.OnlyMelee && !PositionalGeometry.HasPositionals(player.ClassJob.RowId))
        {
            return;
        }

        var targetPosition = target.Position;
        if (Vector3.Distance(player.Position, targetPosition) > 30f)
        {
            return;
        }

        var (requirement, gcdsAway) = Analyze(ReadComboNextAction());
        if (requirement == PositionalRequirement.None)
        {
            _satisfiedSince = null;
            _lastSpoken = PositionalRequirement.None;
            return;
        }

        var zone = PositionalGeometry.Classify(
            PositionalGeometry.RelativeAngle(targetPosition, target.Rotation, player.Position));
        var satisfied = PositionalGeometry.Satisfies(zone, requirement);

        var alpha = EvaluateAlpha(satisfied);
        if (alpha <= 0.002f)
        {
            return;
        }

        MaybeSpeak(requirement);

        // 还剩 2 个 GCD：绿色，从容；只剩 1 个 GCD：黄色，抓紧。
        var baseColor = gcdsAway >= 2
            ? Rgba(80, 230, 130, 1f)
            : Rgba(255, 205, 60, 1f);

        var opacity = Math.Clamp(_config.TextOpacity / 100f, 0.2f, 1f) * alpha;
        var text = requirement == PositionalRequirement.Flank ? "侧面" : "背面";
        DrawBigText(text, MultiplyAlpha(baseColor, opacity));
    }

    private void PollHotkey()
    {
        var down = KeyState[VirtualKey.MENU] && KeyState[VirtualKey.Q];
        if (down && !_hotkeyWasDown)
        {
            _config.Enabled = !_config.Enabled;
            _config.Save();
        }

        _hotkeyWasDown = down;
    }

    private static unsafe uint ReadComboNextAction()
    {
        var manager = ActionManager.Instance();
        if (manager == null)
        {
            return 0u;
        }

        var combo = manager->Combo;
        return combo.Timer > 0f ? combo.Action : 0u;
    }

    /// <summary>
    /// 由"下一个连击技能"推断需求与紧迫度。
    /// 2 = 还有两个 GCD（第一段刚打完），1 = 下一个 GCD 就是身位技能。
    /// </summary>
    private static (PositionalRequirement Requirement, int GcdsAway) Analyze(uint nextAction) => nextAction switch
    {
        HuntersSting => (PositionalRequirement.Flank, 2),
        SwiftskinsSting => (PositionalRequirement.Rear, 2),
        FlankstingStrike or FlanksbaneFang => (PositionalRequirement.Flank, 1),
        HindstingStrike or HindsbaneFang => (PositionalRequirement.Rear, 1),
        _ => (PositionalRequirement.None, 0),
    };

    /// <summary>
    /// 站错：保持满强度显示，直到需求消失；
    /// 站对：保持 CorrectHoldSeconds 秒，然后在 FadeSeconds 内淡出。
    /// </summary>
    private float EvaluateAlpha(bool satisfied)
    {
        if (!satisfied)
        {
            _satisfiedSince = null;
            return 1f;
        }

        var now = DateTime.UtcNow;
        _satisfiedSince ??= now;

        var elapsed = (now - _satisfiedSince.Value).TotalSeconds;
        var hold = Math.Max(0f, _config.CorrectHoldSeconds);

        if (elapsed < hold)
        {
            return 1f;
        }

        if (elapsed < hold + FadeSeconds)
        {
            return (float)(1.0 - ((elapsed - hold) / FadeSeconds));
        }

        return 0f;
    }

    // ---------- 字体：按目标字号重建图集，实现矢量放大 ----------

    private void RebuildFontIfNeeded()
    {
        var want = Math.Clamp(_config.FontSize, 40f, 120f);
        if (_bigFont != null && Math.Abs(_fontSizeLoaded - want) < 0.5f)
        {
            return;
        }

        _bigFont?.Dispose();
        _bigFont = null;
        _fontSizeLoaded = want;

        var path = FindFontFile();
        if (path == null)
        {
            Log.Warning("[PositionalHelper] 未找到中文字体文件，回退到默认字体");
            return;
        }

        try
        {
            _bigFont = PluginInterface.UiBuilder.FontAtlas.NewDelegateFontHandle(e =>
                e.OnPreBuild(tk =>
                {
                    var config = new SafeFontConfig { SizePx = want };
                    tk.AddFontFromFile(path, config);
                }));
        }
        catch (Exception ex)
        {
            Log.Error(ex, "[PositionalHelper] 构建字体失败");
        }
    }

    private static string? FindFontFile()
    {
        string[] candidates =
        {
            @"C:\Windows\Fonts\msyh.ttc",
            @"C:\Windows\Fonts\msyhbd.ttc",
            @"C:\Windows\Fonts\simhei.ttf",
            @"C:\Windows\Fonts\simsun.ttc",
        };

        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    private void DrawBigText(string text, uint color)
    {
        RebuildFontIfNeeded();

        var io = ImGui.GetIO();
        var drawList = ImGui.GetBackgroundDrawList();
        var fontSize = _fontSizeLoaded;

        var font = ImGui.GetFont();
        ILockedImFont? locked = null;

        if (_bigFont is { Available: true })
        {
            locked = _bigFont.TryLock(out _);
            if (locked != null)
            {
                font = locked.ImFont;
            }
        }

        try
        {
            var baseSize = ImGui.CalcTextSize(text);
            var scale = fontSize / MathF.Max(1f, ImGui.GetFont().FontSize);
            var size = baseSize * scale;

            var position = new Vector2(
                (io.DisplaySize.X - size.X) / 2f,
                io.DisplaySize.Y * 0.40f);

            drawList.AddText(font, fontSize, position + new Vector2(2f, 2f), Rgba(0, 0, 0, 0.55f), text);
            drawList.AddText(font, fontSize, position, color, text);
        }
        finally
        {
            locked?.Dispose();
        }
    }

    // ---------- 语音 ----------

    private void MaybeSpeak(PositionalRequirement requirement)
    {
        if (!_config.VoiceEnabled || _config.Volume <= 0f)
        {
            return;
        }

        var now = DateTime.UtcNow;
        if (requirement == _lastSpoken && (now - _lastSpeakAt).TotalSeconds < SpeakCooldownSeconds)
        {
            return;
        }

        _lastSpoken = requirement;
        _lastSpeakAt = now;

        var fileName = requirement == PositionalRequirement.Flank ? "flank.wav" : "rear.wav";
        var dir = PluginInterface.AssemblyLocation.DirectoryName;
        if (dir == null)
        {
            return;
        }

        var source = Path.Combine(dir, "assets", fileName);
        if (!File.Exists(source))
        {
            Log.Warning($"[PositionalHelper] 缺少语音文件: {source}");
            return;
        }

        try
        {
            var volume = (int)Math.Clamp(_config.Volume, 0f, 100f);
            var playable = PrepareScaled(source, volume);
            PlaySound(playable, IntPtr.Zero, SndAsync | SndFileName | SndNoDefault);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "[PositionalHelper] 播放语音失败");
        }
    }

    /// <summary>按音量缩放 PCM 后缓存到临时目录，返回可播放路径。</summary>
    private static string PrepareScaled(string sourcePath, int volume)
    {
        var name = Path.GetFileNameWithoutExtension(sourcePath);
        var cachePath = Path.Combine(Path.GetTempPath(), $"posh_{name}_{volume}.wav");

        if (File.Exists(cachePath))
        {
            return cachePath;
        }

        var data = File.ReadAllBytes(sourcePath);
        if (volume < 100)
        {
            var factor = volume / 100f;
            // 标准 PCM 头 44 字节，之后按 16 位小端样本缩放。
            for (var i = 44; i + 1 < data.Length; i += 2)
            {
                var sample = (short)(data[i] | (data[i + 1] << 8));
                sample = (short)(sample * factor);
                data[i] = (byte)(sample & 0xFF);
                data[i + 1] = (byte)((sample >> 8) & 0xFF);
            }
        }

        File.WriteAllBytes(cachePath, data);
        return cachePath;
    }

    [DllImport("winmm.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool PlaySound(string? pszSound, IntPtr hmod, uint fdwSound);

    // ---------- 颜色 ----------

    private static uint MultiplyAlpha(uint color, float factor)
    {
        var a = (color >> 24) & 0xFF;
        var newAlpha = (uint)Math.Clamp(a * factor, 0f, 255f);
        return (newAlpha << 24) | (color & 0x00FFFFFF);
    }

    private static uint Rgba(byte r, byte g, byte b, float alpha)
    {
        var a = (uint)(Math.Clamp(alpha, 0f, 1f) * 255f);
        return ((uint)a << 24) | ((uint)b << 16) | ((uint)g << 8) | r;
    }
}
