using System;
namespace CodexDesktopPet
{
    internal static class TickPolicy
    {
        // 待機中も次のコマの期限が近ければ早めに起きる。
        internal static int Delay(bool moving, bool fixedPose, double untilFrameMs)
        {
            if (fixedPose) return 500;
            if (moving) return 20;
            if (untilFrameMs <= 100) return (int)Math.Max(10, Math.Ceiling(untilFrameMs));
            return (int)Math.Min(100, Math.Ceiling(untilFrameMs / 2));
        }
    }
}
