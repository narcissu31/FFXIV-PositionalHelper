using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.Command;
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

    private DateTime? _satisfiedSince;
    private bool _hotkeyWasDown;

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

        Log.Information("[PositionalHelper] loaded v2.0.0");
    }

    public void Dispose()
    {
        PluginInterface.UiBuilder.Draw -= Draw;
        PluginInterface.UiBuilder.OpenConfigUi -= ToggleConfig;
        PluginInterface.UiBuilder.OpenMainUi -= ToggleConfig;
        CommandManager.RemoveHandler(CommandName);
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

        // 还剩 2 个 GCD：绿色，从容；只剩 1 个 GCD：黄色，抓紧。
        var color = gcdsAway >= 2
            ? Rgba(80, 230, 130, alpha)
            : Rgba(255, 205, 60, alpha);

        var text = requirement == PositionalRequirement.Flank ? "侧面" : "背面";
        DrawBigText(text, color);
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

    private void DrawBigText(string text, uint color)
    {
        var io = ImGui.GetIO();
        var font = ImGui.GetFont();
        var fontSize = Math.Clamp(_config.FontSize, 12f, 96f);

        var baseSize = ImGui.CalcTextSize(text);
        var scale = fontSize / MathF.Max(1f, font.FontSize);
        var size = baseSize * scale;

        var position = new Vector2(
            (io.DisplaySize.X - size.X) / 2f,
            io.DisplaySize.Y * 0.40f);

        var drawList = ImGui.GetBackgroundDrawList();
        drawList.AddText(font, fontSize, position + new Vector2(2f, 2f), Rgba(0, 0, 0, 0.65f), text);
        drawList.AddText(font, fontSize, position, color, text);
    }

    private static uint Rgba(byte r, byte g, byte b, float alpha)
    {
        var a = (uint)(Math.Clamp(alpha, 0f, 1f) * 255f);
        return (a << 24) | ((uint)b << 16) | ((uint)g << 8) | r;
    }
}
