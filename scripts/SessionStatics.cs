/// <summary>
/// 跨场景残留的静态局内账。新开一局和读档都要清，避免上一局的快捷回复、
/// 聊天追加、朋友圈复读、邮件已读漏到下一局。
/// </summary>
public static class SessionStatics
{
    public static void Reset()
    {
        ChatOverlay.ResetSessionState();
        ReplyEngine.ResetSessionState();
        LiveEvents.ResetSessionState();
        MomentsPage.ResetSessionState();
        MailAppPage.ResetSessionState();
        QqSpaceView.DiscoveredOnce = false;
    }
}
