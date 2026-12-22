# DevNotes · 开发便笺

DevNotes 是一款轻量的 Windows 桌面任务管理工具。开发中途收到需求，按 `Ctrl+Alt+N` 记下标题，稍后再补充截图、链接和截止日期。完成开发后，可以让 Codex 把改动和验证结果写回同一条任务。

[下载 Windows x64 便携版](https://github.com/ScorpionJava/DevNotes/releases/latest) · [更新日志](CHANGELOG.md) · [MIT 许可证](LICENSE)

## 功能特色

- **快速录入与筛选**：按任务编号或标题搜索，按提出人、项目和模块筛选，集中查看今天到期、已逾期、等待中和本周完成的任务。
- **任务附件**：直接粘贴截图、拖入文件或保存需求链接，换个时间继续处理时也能找到上下文。
- **开发记录**：通过命令行追加改动摘要、验证结果和提交链接。暂时没有任务编号的记录可以稍后归类。
- **周报归档**：按周保存、编辑和复制 Markdown 正文，支持从命令行导入。
- **本地存储**：任务、附件、开发记录和周报保存在本机 SQLite 数据库中，可从侧栏导出备份。

## 界面预览

### 任务列表

![按项目筛选未完成的任务，查看任务编号、状态和截止日期](docs/images/main.png)

### 任务详情

![编辑示例任务的项目信息、日期和备注，切换查看附件与开发记录](docs/images/task-detail.png)

## 下载与启动

1. 打开 [最新版本](https://github.com/ScorpionJava/DevNotes/releases/latest)，在 **Assets** 中下载 `DevNotes-v版本号-win-x64.zip`。
2. 将压缩包完整解压到有写入权限的目录。系统需要 Windows 10 版本 1703 或更高版本的 x64 环境及 .NET Framework 4.x。
3. 双击 `DevNotes.exe` 启动桌面端。`DevNotes.Cli.exe` 供 Codex 或脚本调用。

升级前先在侧栏点击「备份数据」，从托盘退出程序，然后在原目录覆盖两个 EXE 文件，保留 `data` 目录。

## 日常使用

- 按 `Ctrl+Alt+N` 唤出窗口，输入标题后回车。如果主快捷键被占用，应用会尝试 `Ctrl+Alt+Shift+N`。状态栏显示当前快捷键。关闭窗口会将便笺收进托盘，从托盘菜单选择「退出」可结束程序。
- 双击任务编辑提出人、项目、模块、需求内容、状态、日期和备注。选「已完成」会填写完成日期，重新打开任务时可通过状态切回待办。
- 在「附件」页拖入文件、粘贴截图或添加链接。单文件上限 20 MB。文件导入后保存在 SQLite 中，可从同一页另存。
- 点击「备份数据」导出包含任务、开发记录、周报与附件的 SQLite 文件。恢复时先退出便笺并暂停命令行写入，保留当前数据库的副本，再将备份复制为数据目录下的 `tasks.sqlite3`。

默认数据文件位于两个程序旁的 `data\tasks.sqlite3`。移动程序时也要带上 `data` 目录。如需将数据放在独立目录，从启动桌面程序与命令行的环境中设置相同的 `DEVNOTES_DATA_DIR`。

## 保存周报

在主窗口打开「周报」，可按日期查看历史正文、编辑或复制。新建时选择该周任一天，列表显示周一至周五的日期。每周保存一份，正文支持直接粘贴 Markdown，保留项目小节、编号和换行。

Codex 整理完周报后，可以用 `DevNotes.Cli.exe weekly-report <UTF-8 JSON 文件>` 直接保存。JSON 填写 `weekStart`（周一日期，格式为 `yyyy-MM-dd`）、`title` 和 `body`（完整正文）。重复提交同一份正文会返回该周日期，已有同周的不同内容时，打开桌面界面编辑。

## 接入 Codex

源码仓库中的 [AGENTS.md](https://github.com/ScorpionJava/DevNotes/blob/main/AGENTS.md) 包含开发记录约定。其他项目可把同一段约定合并进项目的 `AGENTS.md`，将命令行路径换成本机实际位置。新会话读取到约定后，在交给 Codex 的需求里附上便笺编号，例如「处理 DEV-001，修复列表分页」。如果 Codex 的沙箱限制数据库所在目录的写入，需按当前会话的权限机制允许该条写入，或给桌面与命令行配置同一可写数据目录。

下面的示例在发布包解压目录中运行。使用源码构建时，先进入 `dist` 目录。示例会在「待归类」中新增一条记录，若要关联已有任务，在 JSON 中加上 `task` 字段。

CLI 读取 UTF-8 JSON。必填字段为 `eventId` 和 `summary`。可选字段包括 `task`（任务编号）、`verification`（验证结果）、`repository`（项目目录）及 `reference`（提交或 PR 链接）。

```powershell
$notePath = Join-Path ([System.IO.Path]::GetTempPath()) ("devnotes-" + [Guid]::NewGuid() + ".json")
try {
    @{
        eventId = [Guid]::NewGuid().ToString()
        summary = '修复列表分页'
        verification = '手动验证最后一页和空结果'
        repository = (Get-Location).Path
    } | ConvertTo-Json | Set-Content -LiteralPath $notePath -Encoding UTF8
    .\DevNotes.Cli.exe record $notePath
    if ($LASTEXITCODE -ne 0) { throw '开发记录写入失败。' }
}
finally {
    Remove-Item -LiteralPath $notePath -ErrorAction SilentlyContinue
}
```

使用 `record` 时，省略 `task` 会将开发记录放入「待归类」。相同 `eventId` 的重试返回原记录。每次新的开发工作使用一个新事件编号。

使用 `DevNotes.Cli.exe complete <UTF-8 JSON 文件>` 可以在后台将任务设为「已完成」并关联开发记录。填写 `eventId`、`summary` 和实际 `verification`。已知编号时传 `task`。否则传 `project`、`title`，可另传 `keyword` 查找同项目中的任务。没有匹配时按标题新建。匹配到多条时，CLI 返回候选编号，供调用方用明确的 `task` 重试。

可传 `module`、`description` 补全空字段，用 `completedDate` 指定完成日期（`yyyy-MM-dd`，默认当天）。实际验证结果和待部署事项写入 `verification`，CLI 会将其追加到任务备注。执行成功后返回记录 ID、任务编号、状态和完成日期。重试复用原 `eventId`。

## 从源码构建

在项目根目录打开 PowerShell。构建使用 Windows 自带的 C# 编译器和 SQLite，无需下载 NuGet 包。

```powershell
.\build.ps1
.\dist\DevNotes.exe
```

发布时将版本标签（例如 `v1.0.1`）推送到 GitHub。GitHub Actions 会从标签对应的代码编译，将两个 EXE、README、界面预览图、更新日志和许可证打包。解压验证 CLI 和文档资源后，工作流会将 ZIP 文件附到对应的 Release。

## 开源协议

DevNotes 采用 [MIT 许可证](LICENSE)。使用、修改和分发时，请保留版权声明与许可声明。
