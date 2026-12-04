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
            var r = region.Value;
            var rect = new Rect2I((int)r.Position.X, (int)r.Position.Y, (int)r.Size.X, (int)r.Size.Y);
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
                gm.RecordChoice("share_saved", gm.GetChoice("share_saved") + 1);
                Achievements.Check(gm);
            }
        }
        onSaved?.Invoke(err == Error.Ok ? ProjectSettings.GlobalizePath(path) : "");
    }
}
