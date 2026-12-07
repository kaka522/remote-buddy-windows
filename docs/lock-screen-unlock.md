# 锁屏自动解锁（Unlock & Type Password）

遥控器电源键在锁屏时自动输入密码并回车。本文说明实现方式、安全边界和已知限制。

## 使用流程

1. 打开「通用 → 锁屏自动解锁」，输入 Windows 登录密码（或 PIN 对应的密码）并保存。
2. 打开「按键映射」，把某个键（例如电源键）的单击动作设为「解锁并输入密码」。
3. 锁屏后按一次该键，密码会被输入并回车。

密码只在**检测到确实处于锁屏状态**时才发送；桌面未锁定时动作直接放弃并给出提示反馈，避免把密码打进文档或聊天窗口。

## 实现结构

| 环节 | 代码 |
| --- | --- |
| 密码存储 | `Platform.Windows/Security/UnlockSecretStore.cs`，Windows 凭据管理器（Generic 凭据，`LocalMachine` 持久化），不写入 `config.json` |
| 锁屏判定 | `Platform.Windows/Security/WorkstationLockState.cs`，`OpenInputDesktop` + 桌面名比对（`Winlogon` ≠ `Default`） |
| 动作入口 | `MainViewModel.ExecuteButtonAction` 的 `ButtonAction.UnlockComputer` 分支，带 1.5 秒防抖 |
| 输入执行 | `Platform.Windows/Security/UnlockTyper.cs`，独立进程 `RemoteBuddy.App.exe --unlock-typer` |
| 动作定义 | `ButtonAction.UnlockComputer = 68`，归入「系统与媒体」分类 |

### 为什么要另起一个进程

`SetThreadDesktop` 要求线程尚未创建任何窗口或钩子，WPF 主线程不满足。因此动作触发时拉起同一个可执行文件的 `--unlock-typer` 模式：该模式不初始化 UI，直接在新线程里打开输入桌面、切换到 `Winlogon` 桌面，再用 `SendInput` 逐字符发送 `KEYEVENTF_UNICODE` 按键，最后发回车。

执行顺序：按一次 Ctrl 唤醒锁屏界面（不产生字符）→ 等待 400 ms → 逐字符输入（每字符 25 ms）→ 等待 120 ms → 回车。

## 安全边界

- 密码只存在于 Windows 凭据管理器中，属于当前用户在该机器上的凭据；`config.json` 与本仓库都不含密码。
- 只有 `WorkstationLockState.IsLocked()` 为真时才投递按键，避免明文密码被输入到普通窗口。
- 触发有 1.5 秒防抖，连按不会重复输入。
- 该功能等价于「把密码交给本机程序自动键入」，能读到你 Windows 账户权限的人也能通过系统工具读回该凭据。不接受这一点时不要启用。
- 程序需要以管理员身份运行才能打开安全桌面。

## 已知限制

- **按键能否在锁屏时被捕获**，取决于遥控器走哪条链路。Chromecast（G9N9N 系）走 BthPort ETW，属于内核事件，锁屏时仍可收到；完全依赖 Raw Input 的遥控器在锁屏后输入会交给 Winlogon 桌面，本进程收不到该按键，需要后续用 ETW 通道或安全桌面内监听补足。
- 输入法处于中文模式、或账户使用 Windows Hello PIN 而非密码时，键入内容可能不符合预期；请使用账户密码并在锁屏状态下实测一次。
- 域账户、智能卡、需要额外验证方式（如 FIDO 密钥）的登录方式不支持。
- 多显示器、远程桌面会话下 `OpenInputDesktop` 的行为可能与本地会话不同。

## 后续可做

- 为 Raw Input 型遥控器补一条安全桌面内监听通道（安全桌面上的低级键盘钩子或 BthPort ETW 兜底）。
- 失败重试与「密码错误」反馈。
- 与 macOS 版共用同一套动作命名与配置语义。