using System;
using System.Numerics;

namespace PositionalHelper;

public enum PositionalZone
{
    Unknown = 0,
    Front,
    FlankLeft,
    FlankRight,
    Rear,
}

/// <summary>
/// 身位几何计算。FFXIV 的朝向约定：容器的 Rotation 为 0 时面朝 +Z，
/// 世界方向向量 = (sin(a), 0, cos(a))。
/// </summary>
public static class PositionalGeometry
{
    /// <summary>正面半角，45°。</summary>
    public const float FrontHalfAngle = MathF.PI / 4f;

    /// <summary>背面半角，45°。</summary>
    public const float RearHalfAngle = MathF.PI / 4f;

    public static float NormalizeAngle(float radians)
    {
        if (float.IsNaN(radians))
        {
            return 0f;
        }

        while (radians > MathF.PI)
        {
            radians -= MathF.Tau;
        }

        while (radians < -MathF.PI)
        {
            radians += MathF.Tau;
        }

        return radians;
    }

    /// <summary>玩家相对目标的方位角，正值表示玩家在目标右侧。</summary>
    public static float RelativeAngle(Vector3 targetPosition, float targetRotation, Vector3 playerPosition)
    {
        var delta = playerPosition - targetPosition;
        var world = MathF.Atan2(delta.X, delta.Z);
        return NormalizeAngle(world - targetRotation);
    }

    public static PositionalZone Classify(float relativeAngle)
    {
        var abs = MathF.Abs(relativeAngle);
        if (abs <= FrontHalfAngle)
        {
            return PositionalZone.Front;
        }

        if (abs >= MathF.PI - RearHalfAngle)
        {
            return PositionalZone.Rear;
        }

        return relativeAngle > 0f ? PositionalZone.FlankRight : PositionalZone.FlankLeft;
    }

    /// <summary>带身位要求的近战 DPS 职业 Id（ClassJob.RowId）。</summary>
    private static readonly uint[] MeleeWithPositionals =
    {
        20, // 格斗家 / 武僧
        22, // 枪术师 / 龙骑士
        30, // 双剑师 / 忍者
        34, // 武士
        39, // 钐镰客
        41, // 蛇武（蝰蛇剑士）
    };

    public static bool HasPositionals(uint classJobId)
    {
        foreach (var id in MeleeWithPositionals)
        {
            if (id == classJobId)
            {
                return true;
            }
        }

        return false;
    }

    public static string ZoneName(PositionalZone zone) => zone switch
    {
        PositionalZone.Front => "正面",
        PositionalZone.FlankLeft => "侧面",
        PositionalZone.FlankRight => "侧面",
        PositionalZone.Rear => "背面",
        _ => string.Empty,
    };
}
