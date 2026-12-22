# 开发记录

一次实际修改项目的工作完成并获得验证结果后，在回复前使用项目根目录下的 `dist\DevNotes.Cli.exe` 后台登记开发记录。工作区要求一并完成任务时使用 `complete <UTF-8 JSON 文件>`，仅追加记录时使用 `record <UTF-8 JSON 文件>`。输入方式见 [README.md](README.md)。

- 用户在当前工作提供了 `DEV-...` 任务编号时将其填入 `task`。省略未知任务编号，方便用户在便笺中归类。
- `summary` 填实际改动，`verification` 填实际验证结果，`repository` 填项目目录，已有提交或 PR 链接时填入 `reference`。同一条记录重试时复用 `eventId`。
- 确认命令退出码和返回的任务编号。使用 `complete` 时确认返回的状态和完成日期。写入受当前会话权限限制或失败时，在交付中说明原因。
