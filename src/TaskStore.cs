using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace DevNotes
{
    internal enum TaskStatus { Todo, InProgress, Waiting, Done }
    internal enum TaskView { Open, Due, Waiting, CompletedThisWeek, All }

    internal sealed class TaskItem
    {
        internal long Id;
        internal long Revision;
        internal string Title;
        internal string Requester = "";
        internal string Project = "";
        internal string Module = "";
        internal string Description = "";
        internal string Notes = "";
        internal string Requested;
        internal string Due;
        internal string Completed;
        internal TaskStatus Status;

        internal string Number { get { return FormatNumber(Id); } }

        internal static string FormatNumber(long id)
        {
            return "DEV-" + id.ToString("D3", CultureInfo.InvariantCulture);
        }
    }

    internal sealed class Attachment
    {
        internal long Id;
        internal string Name;
        internal string Url;
        internal byte[] Data { get; set; }
        public override string ToString() { return Name; }
    }

    internal sealed class DevelopmentRecord
    {
        internal long Id;
        internal long TaskId;
        internal string Summary;
        internal string Verification;
        internal string Repository;
        internal string Reference;
        internal string Created;
    }

    internal sealed class TaskCompletion
    {
        internal string Project { get; set; }
        internal string Title { get; set; }
        internal string Keyword { get; set; }
        internal string Module { get; set; }
        internal string Description { get; set; }
        internal string Date { get; set; }
    }

    internal sealed class WeeklyReport
    {
        internal DateTime WeekStart;
        internal string Title;
        internal string Body;
        internal long Revision;

        internal static DateTime MondayOf(DateTime day)
        {
            return day.Date.AddDays(-(((int)day.DayOfWeek + 6) % 7));
        }

        public override string ToString()
        {
            return TaskStore.DateText(WeekStart) + " 至 " + TaskStore.DateText(WeekStart.AddDays(4)) + "   " + Title;
        }
    }

    internal sealed class TaskStore : IDisposable
    {
        internal const int MaxAttachmentBytes = 20 * 1024 * 1024;
        internal static readonly string[] StatusLabels = { "待办", "进行中", "等待中", "已完成" };
        private readonly Database database;

        internal TaskStore()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(DataPath));
            database = new Database(DataPath);
            try
            {
                long version = database.Query("PRAGMA user_version", row => row.Number(0)).Single();
                if (version > 2)
                    throw new InvalidOperationException("此数据文件需要更新版本的开发便笺。");
                if (version < 2)
                {
                    database.Transaction(() =>
                    {
                        if (version == 0)
                        {
                            database.Execute(@"CREATE TABLE IF NOT EXISTS tasks (
                                id INTEGER PRIMARY KEY AUTOINCREMENT, revision INTEGER NOT NULL DEFAULT 1,
                                title TEXT NOT NULL, requester TEXT NOT NULL, project TEXT NOT NULL, module TEXT NOT NULL,
                                description TEXT NOT NULL, notes TEXT NOT NULL, requested TEXT NOT NULL,
                                due TEXT, completed TEXT, status INTEGER NOT NULL CHECK (status BETWEEN 0 AND 3))");
                            database.Execute(@"CREATE TABLE IF NOT EXISTS attachments (
                                id INTEGER PRIMARY KEY, task_id INTEGER NOT NULL REFERENCES tasks(id) ON DELETE CASCADE,
                                name TEXT NOT NULL, url TEXT, data BLOB, CHECK ((url IS NULL) != (data IS NULL)))");
                            database.Execute(@"CREATE TABLE IF NOT EXISTS records (
                                id INTEGER PRIMARY KEY, task_id INTEGER REFERENCES tasks(id),
                                event_id TEXT NOT NULL UNIQUE, created TEXT NOT NULL, summary TEXT NOT NULL,
                                verification TEXT NOT NULL, repository TEXT NOT NULL, reference TEXT NOT NULL)");
                            database.Execute("CREATE INDEX IF NOT EXISTS attachments_task ON attachments(task_id)");
                            database.Execute("CREATE INDEX IF NOT EXISTS records_task ON records(task_id)");
                        }
                        database.Execute(@"CREATE TABLE IF NOT EXISTS weekly_reports (
                            week_start TEXT PRIMARY KEY NOT NULL, title TEXT NOT NULL, body TEXT NOT NULL,
                            revision INTEGER NOT NULL DEFAULT 1)");
                        database.Execute("PRAGMA user_version = 2");
                    });
                }
            }
            catch
            {
                database.Dispose();
                throw;
            }
        }

        internal static string DataPath
        {
            get
            {
                string folder = Environment.GetEnvironmentVariable("DEVNOTES_DATA_DIR");
                if (string.IsNullOrWhiteSpace(folder))
                    folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data");
                return Path.GetFullPath(Path.Combine(folder, "tasks.sqlite3"));
            }
        }

        internal static string DateText(DateTime date)
        {
            return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        internal long DataVersion
        {
            get { return database.Query("PRAGMA data_version", row => row.Number(0)).Single(); }
        }

        internal List<TaskItem> FindTasks(TaskView view, string search, string requester, string project, string module)
        {
            var where = new List<string>();
            var parameters = new List<object>();
            DateTime today = DateTime.Today;
            switch (view)
            {
                case TaskView.Open: where.Add("status < 3"); break;
                case TaskView.Due:
                    where.Add("status < 3 AND due <= ?");
                    parameters.Add(DateText(today));
                    break;
                case TaskView.Waiting: where.Add("status = 2"); break;
                case TaskView.CompletedThisWeek:
                    where.Add("status = 3 AND completed >= ?");
                    parameters.Add(DateText(WeeklyReport.MondayOf(today)));
                    break;
            }
            if (!string.IsNullOrWhiteSpace(search))
            {
                where.Add(@"instr(lower(title || char(10) || description || char(10) || notes
                    || char(10) || requester || char(10) || project || char(10) || module
                    || char(10) || printf('DEV-%03d', id)), lower(?)) > 0");
                parameters.Add(search.Trim());
            }
            foreach (var filter in new[] { new { Column = "requester", Value = requester },
                                          new { Column = "project", Value = project },
                                          new { Column = "module", Value = module } })
            {
                if (string.IsNullOrEmpty(filter.Value))
                    continue;
                where.Add(filter.Column + " = ?");
                parameters.Add(filter.Value);
            }
            string sql = "SELECT id, title, requester, project, module, requested, due, completed, status FROM tasks";
            if (where.Count > 0)
                sql += " WHERE " + string.Join(" AND ", where);
            sql += " ORDER BY status = 3, CASE WHEN status < 3 THEN due IS NULL END, CASE WHEN status < 3 THEN due END, completed DESC, id DESC";
            return database.Query(sql, row => new TaskItem
            {
                Id = row.Number(0), Title = row.Text(1), Requester = row.Text(2), Project = row.Text(3),
                Module = row.Text(4), Requested = row.Text(5), Due = row.Text(6), Completed = row.Text(7),
                Status = (TaskStatus)row.Number(8)
            }, parameters.ToArray());
        }

        internal List<WeeklyReport> ListWeeklyReports()
        {
            return database.Query("SELECT week_start, title FROM weekly_reports ORDER BY week_start DESC",
                row => new WeeklyReport
                {
                    WeekStart = DateTime.ParseExact(row.Text(0), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                    Title = row.Text(1)
                });
        }

        internal WeeklyReport GetWeeklyReport(DateTime weekStart)
        {
            return database.Query("SELECT title, body, revision FROM weekly_reports WHERE week_start = ?",
                row => new WeeklyReport
                {
                    WeekStart = weekStart, Title = row.Text(0), Body = row.Text(1), Revision = row.Number(2)
                }, DateText(weekStart)).SingleOrDefault();
        }

        internal void SaveWeeklyReport(WeeklyReport report)
        {
            string title = (report.Title ?? "").Trim();
            if (title.Length == 0 || title.Length > 240 || title.IndexOfAny(new[] { '\r', '\n' }) >= 0)
                throw new ArgumentException("周报标题须为 1 至 240 字的单行文字。");
            if (string.IsNullOrWhiteSpace(report.Body))
                throw new ArgumentException("请输入周报正文。");
            if (report.WeekStart != WeeklyReport.MondayOf(report.WeekStart))
                throw new ArgumentException("周报起始日期须为周一。");

            string week = DateText(report.WeekStart);
            if (report.Revision == 0)
            {
                database.Transaction(() =>
                {
                    WeeklyReport existing = GetWeeklyReport(report.WeekStart);
                    if (existing == null)
                        database.Execute("INSERT INTO weekly_reports (week_start, title, body) VALUES (?, ?, ?)",
                            week, title, report.Body);
                    else if (existing.Title != title || existing.Body != report.Body)
                        throw new InvalidOperationException("该周已有周报。请打开已有周报编辑。");
                });
            }
            else
            {
                database.Execute(@"UPDATE weekly_reports SET title = ?, body = ?, revision = revision + 1
                    WHERE week_start = ? AND revision = ?", title, report.Body, week, report.Revision);
                if (database.Changes != 1)
                    throw new InvalidOperationException("周报已在其他窗口修改。请先复制当前正文，再重新打开该周。");
            }
        }

        internal string[][] Suggestions()
        {
            return new[] { "requester", "project", "module" }.Select(column =>
                database.Query("SELECT DISTINCT " + column + " FROM tasks WHERE " + column +
                    " <> '' ORDER BY " + column + " COLLATE NOCASE", row => row.Text(0)).ToArray()).ToArray();
        }

        internal TaskItem GetTask(long id)
        {
            return database.Query(@"SELECT id, revision, title, requester, project, module,
                description, notes, requested, due, completed, status FROM tasks WHERE id = ?", row => new TaskItem
            {
                Id = row.Number(0), Revision = row.Number(1), Title = row.Text(2), Requester = row.Text(3),
                Project = row.Text(4), Module = row.Text(5), Description = row.Text(6), Notes = row.Text(7),
                Requested = row.Text(8), Due = row.Text(9), Completed = row.Text(10), Status = (TaskStatus)row.Number(11)
            }, id).Single();
        }

        internal long SaveTask(TaskItem task, List<Attachment> added, List<long> removed)
        {
            long id = 0;
            database.Transaction(() =>
            {
                id = SaveTaskRow(task);
                if (removed != null)
                    foreach (long attachmentId in removed)
                        database.Execute("DELETE FROM attachments WHERE id = ? AND task_id = ?", attachmentId, id);
                if (added != null)
                    foreach (Attachment attachment in added)
                        database.Execute("INSERT INTO attachments (task_id, name, url, data) VALUES (?, ?, ?, ?)",
                            id, attachment.Name, attachment.Url, attachment.Data);
            });
            return id;
        }

        private long SaveTaskRow(TaskItem task)
        {
            string completed = task.Status == TaskStatus.Done ? task.Completed ?? DateText(DateTime.Today) : null;
            object[] values = { task.Title, task.Requester, task.Project, task.Module, task.Description,
                task.Notes, task.Requested, task.Due, completed, task.Status };
            if (task.Id == 0)
            {
                database.Execute(@"INSERT INTO tasks
                    (title, requester, project, module, description, notes, requested, due, completed, status)
                    VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)", values);
                return database.LastId;
            }
            database.Execute(@"UPDATE tasks SET title = ?, requester = ?, project = ?, module = ?,
                description = ?, notes = ?, requested = ?, due = ?, completed = ?, status = ?,
                revision = revision + 1 WHERE id = ? AND revision = ?",
                values.Concat(new object[] { task.Id, task.Revision }).ToArray());
            if (database.Changes != 1)
                throw new InvalidOperationException("这条任务已在另一个窗口更新，请重新打开后再编辑。");
            return task.Id;
        }

        internal List<Attachment> GetAttachments(long taskId)
        {
            return database.Query("SELECT id, name, url FROM attachments WHERE task_id = ? ORDER BY id",
                row => new Attachment { Id = row.Number(0), Name = row.Text(1), Url = row.Text(2) }, taskId);
        }

        internal byte[] ReadAttachment(long id)
        {
            return database.Query("SELECT data FROM attachments WHERE id = ? AND url IS NULL", row => row.Bytes(0), id).Single();
        }

        internal List<DevelopmentRecord> GetRecords(long? taskId)
        {
            return database.Query(@"SELECT id, summary, verification, repository, reference, created
                FROM records WHERE task_id IS ? ORDER BY id DESC", row => new DevelopmentRecord
            {
                Id = row.Number(0), Summary = row.Text(1), Verification = row.Text(2), Repository = row.Text(3),
                Reference = row.Text(4), Created = row.Text(5)
            }, taskId);
        }

        internal int UnassignedCount()
        {
            return (int)database.Query("SELECT count(*) FROM records WHERE task_id IS NULL", row => row.Number(0)).Single();
        }

        internal void AssignRecord(long recordId, long taskId)
        {
            database.Execute("UPDATE records SET task_id = ? WHERE id = ? AND task_id IS NULL", taskId, recordId);
            if (database.Changes != 1)
                throw new InvalidOperationException("这条记录已归类，请重新打开待归类列表。");
        }

        internal DevelopmentRecord AppendRecord(long? taskId, string eventId, string summary,
            string verification, string repository, string reference, TaskCompletion completion = null)
        {
            DevelopmentRecord record = null;
            database.Transaction(() =>
            {
                record = database.Query("SELECT id, task_id FROM records WHERE event_id = ?",
                    row => new DevelopmentRecord { Id = row.Number(0), TaskId = row.Number(1) }, eventId).SingleOrDefault();
                if (completion != null)
                {
                    if (record != null && record.TaskId > 0)
                    {
                        if (taskId.HasValue && taskId.Value != record.TaskId)
                            throw new InvalidOperationException("开发记录已关联 " + TaskItem.FormatNumber(record.TaskId) + "。");
                        taskId = record.TaskId;
                    }
                    taskId = CompleteTask(taskId, completion, verification);
                    if (record != null && record.TaskId == 0)
                    {
                        AssignRecord(record.Id, taskId.Value);
                        record.TaskId = taskId.Value;
                    }
                }
                if (record != null)
                    return;
                if (taskId.HasValue && database.Query("SELECT id FROM tasks WHERE id = ?", row => row.Number(0), taskId).Count == 0)
                    throw new InvalidOperationException("找不到任务 " + TaskItem.FormatNumber(taskId.Value) + "。");
                database.Execute(@"INSERT INTO records (task_id, event_id, created, summary, verification, repository, reference)
                    VALUES (?, ?, ?, ?, ?, ?, ?)", taskId, eventId, DateTimeOffset.UtcNow.ToString("O"),
                    summary, verification, repository, reference);
                record = new DevelopmentRecord { Id = database.LastId, TaskId = taskId.GetValueOrDefault() };
            });
            return record;
        }

        private long CompleteTask(long? taskId, TaskCompletion completion, string verification)
        {
            if (!taskId.HasValue)
            {
                if (completion.Project.Length == 0 || completion.Title.Length == 0)
                    throw new ArgumentException("未提供任务编号时，需要填写 project 和 title。");
                List<TaskItem> matches = FindTasks(TaskView.All, completion.Title, null, completion.Project, null)
                    .Where(task => string.Equals(task.Title, completion.Title, StringComparison.OrdinalIgnoreCase)).ToList();
                if (matches.Count == 0 && completion.Keyword.Length > 0)
                    matches = FindTasks(TaskView.All, completion.Keyword, null, completion.Project, null);
                if (matches.Count > 1)
                    throw new InvalidOperationException("找到多个任务，请指定编号：" +
                        string.Join("、", matches.Select(task => task.Number + " " + task.Title)));
                if (matches.Count == 1)
                    taskId = matches[0].Id;
            }

            TaskItem target = taskId.HasValue ? GetTask(taskId.Value) : new TaskItem
            {
                Title = completion.Title, Requested = completion.Date
            };
            string project = string.IsNullOrEmpty(target.Project) ? completion.Project : target.Project;
            string module = string.IsNullOrEmpty(target.Module) ? completion.Module : target.Module;
            string description = string.IsNullOrEmpty(target.Description) ? completion.Description : target.Description;
            string notes = target.Notes;
            string entry = verification.Trim();
            string normalizedNotes = "\n\n" + notes.Replace("\r\n", "\n") + "\n\n";
            string normalizedEntry = "\n\n" + entry.Replace("\r\n", "\n") + "\n\n";
            if (normalizedNotes.IndexOf(normalizedEntry, StringComparison.Ordinal) < 0)
                notes = notes.Length == 0 ? entry : notes + Environment.NewLine + Environment.NewLine + entry;
            if (target.Status == TaskStatus.Done && target.Completed != null && target.Project == project &&
                target.Module == module && target.Description == description && target.Notes == notes)
                return target.Id;

            target.Project = project;
            target.Module = module;
            target.Description = description;
            target.Notes = notes;
            target.Status = TaskStatus.Done;
            target.Completed = target.Completed ?? completion.Date;
            return SaveTaskRow(target);
        }

        internal void Backup(string path)
        {
            string target = Path.GetFullPath(path);
            if (string.Equals(target, DataPath, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("请把备份保存到另一个文件。");
            string temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                database.CopyTo(temporary);
                if (File.Exists(target))
                    File.Replace(temporary, target, null);
                else
                    File.Move(temporary, target);
            }
            finally
            {
                if (File.Exists(temporary))
                    File.Delete(temporary);
            }
        }

        public void Dispose() { database.Dispose(); }
    }
}
