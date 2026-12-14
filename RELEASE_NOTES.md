# SRPRecorder2027 0.2.17

- Windows 和 Apple 芯片 Mac：PIN 只解锁本机保存的令牌。只有 GitHub 验证令牌有效且账号匹配后，才进入已登录状态。
- 令牌失效时提示改用有效令牌；网络或服务临时不可用时不建立会话，也不清除原来的 PIN 设置。
- 安装包不包含用户数据或登录信息。Windows 请完整解压 ZIP；Mac 版支持 Apple 芯片（macOS 15+），未做 Apple 公证。请核对随附的 SHA-256。

## English
PIN unlock now verifies the saved token and account with GitHub before signing in. An expired or revoked token requires token sign-in. A temporary network error leaves the saved PIN intact without granting a session. The Apple silicon DMG is not notarized.
