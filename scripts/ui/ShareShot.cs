using Godot;
using System;

/// <summary>
/// 截图小工具：F12 全屏截图、结算页「我的后来」分享卡都走这里。
/// 存到 user://screenshots/，文件名带时间戳，不覆盖旧图。
/// </summary>
public static class ShareShot
{
    /// <summary>等画面稳定后截取视口（可只截一块区域），返回存好的绝对路径；失败返回空串</summary>
    /// <param name="delaySeconds">先等这么久（分享卡入场动画落定再截，免得截到半透明的中间帧）</param>
    public static async void Capture(Node host, Rect2? region, string prefix, Action<string> onSaved, float delaySeconds = 0f)
    {
        if (delaySeconds > 0f)
            await host.ToSignal(host.GetTree().CreateTimer(delaySeconds), SceneTreeTimer.SignalName.Timeout);
        // 等两帧：浮层先画出来，截到的才是眼前这一帧
        await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        if (!GodotObject.IsInstanceValid(host))
            return;

        var img = host.GetViewport().GetTexture().GetImage();
        if (img == null || img.IsEmpty())
        {
            onSaved?.Invoke("");
            return;
        }
        if (region.HasValue)
        {
            // Control 坐标是视口设计分辨率（1920×1080）；截图像素可能是窗口覆盖分辨率（如 1280×720）
            var r = region.Value;
            var vpSize = host.GetViewport().GetVisibleRect().Size;
            float sx = vpSize.X > 1f ? img.GetWidth() / vpSize.X : 1f;
            float sy = vpSize.Y > 1f ? img.GetHeight() / vpSize.Y : 1f;
            var rect = new Rect2I(
                (int)Math.Floor(r.Position.X * sx),
                (int)Math.Floor(r.Position.Y * sy),
                Math.Max(1, (int)Math.Ceiling(r.Size.X * sx)),
                Math.Max(1, (int)Math.Ceiling(r.Size.Y * sy)));
            rect = rect.Intersection(new Rect2I(0, 0, img.GetWidth(), img.GetHeight()));
            if (rect.Size.X > 8 && rect.Size.Y > 8)
                img = img.GetRegion(rect);
        }

        string dir = "user://screenshots";
        DirAccess.MakeDirRecursiveAbsolute(dir);
        string stamp = Time.GetDatetimeStringFromSystem().Replace(":", "-").Replace("T", "_");
        string path = $"{dir}/{prefix}_{stamp}.png";
        var err = img.SavePng(path);
        // 「发给一个人看」：每成功存下一张记一笔
        if (err == Error.Ok)
        {
            var gm = GameManager.Instance;
            if (gm != null)
            {
                int prev = gm.GetChoice("share_saved");
                gm.RecordChoice("share_saved", (prev < 0 ? 0 : prev) + 1);
                Achievements.Check(gm);
            }
        }
        onSaved?.Invoke(err == Error.Ok ? ProjectSettings.GlobalizePath(path) : "");
    }
}
