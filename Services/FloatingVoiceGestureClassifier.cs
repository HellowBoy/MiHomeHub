// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using System;

namespace MiHomeHub.Services;

/// <summary>悬浮圆环按住滑动的四象限手势判定结果（斜十字 45° 分区）。</summary>
public enum FloatVoiceGesture
{
    None,
    SendToAi,
    SendToSpeaker,
    Cancel,
}

public static class FloatingVoiceGestureClassifier
{
    public const double DeadZoneDip = 16.0;

    /// <summary>
    /// 以按下点为圆心，用斜十字（|dx| = |dy|）划分上下左右四个扇区：
    /// - 移动距离小于死区：None（松手静默取消）
    /// - 上扇区（dy &lt; 0 且 |dy| &gt;= |dx|）：SendToAi
    /// - 下扇区（dy &gt; 0 且 |dy| &gt;= |dx|）：SendToSpeaker
    /// - 左/右扇区（|dx| &gt; |dy|）：Cancel
    /// </summary>
    public static FloatVoiceGesture Classify(double dx, double dy, double deadZone = DeadZoneDip)
    {
        if (dx * dx + dy * dy < deadZone * deadZone)
            return FloatVoiceGesture.None;

        var adx = Math.Abs(dx);
        var ady = Math.Abs(dy);
        if (ady >= adx)
            return dy < 0 ? FloatVoiceGesture.SendToAi : FloatVoiceGesture.SendToSpeaker;

        return FloatVoiceGesture.Cancel;
    }
}
