using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace DevNotes
{
    internal static class Recorder
    {
        public static int Main(string[] arguments)
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            if (arguments.Length == 0 || arguments[0] == "--help")
            {
                Console.WriteLine("DevNotes.Cli.exe record <UTF-8 JSON 文件>");
                Console.WriteLine("DevNotes.Cli.exe complete <UTF-8 JSON 文件>");
                Console.WriteLine("DevNotes.Cli.exe weekly-report <UTF-8 JSON 文件>（weekStart、title、body）");
                Console.WriteLine("字段为 eventId、summary、task、verification、repository、reference。");
                Console.WriteLine("complete 另支持 project、title、keyword、module、description、completedDate。");
                return arguments.Length == 0 ? 2 : 0;
            }

            try
            {
                if (arguments.Length != 2 || (arguments[0] != "record" && arguments[0] != "complete" &&
                    arguments[0] != "weekly-report"))
                    throw new ArgumentException("请使用 record、complete 或 weekly-report <JSON 文件>。");
                bool complete = arguments[0] == "complete";
                var inputFile = new FileInfo(arguments[1]);
                if (inputFile.Length > 128 * 1024)
                    throw new ArgumentException("记录文件最多 128 KB。");

                var json = new JavaScriptSerializer();
                string payload = File.ReadAllText(inputFile.FullName, new UTF8Encoding(false, true));
                if (arguments[0] == "weekly-report")
                {
                    var weekly = json.Deserialize<WeeklyReportInput>(payload);
                    DateTime weekStart;
                    if (weekly == null || !DateTime.TryParseExact(weekly.weekStart, "yyyy-MM-dd",
                        CultureInfo.InvariantCulture, DateTimeStyles.None, out weekStart))
                        throw new ArgumentException("weekStart 应为 yyyy-MM-dd 格式的周一日期。");
                    using (var store = new TaskStore())
                        store.SaveWeeklyReport(new WeeklyReport { WeekStart = weekStart, Title = weekly.title, Body = weekly.body });
                    Console.WriteLine(json.Serialize(new { weekStart = TaskStore.DateText(weekStart) }));
                    return 0;
                }

                var input = json.Deserialize<RecordInput>(payload);
                if (input == null || string.IsNullOrWhiteSpace(input.eventId) || string.IsNullOrWhiteSpace(input.summary))
                    throw new ArgumentException("eventId 和 summary 为必填项。");

                long? taskId = null;
                if (!string.IsNullOrWhiteSpace(input.task))
                {
                    string number = input.task.Trim();
                    long id;
                    if (!number.StartsWith("DEV-", StringComparison.OrdinalIgnoreCase) ||
                        !long.TryParse(number.Substring(4), NumberStyles.None, CultureInfo.InvariantCulture, out id) || id <= 0)
                        throw new ArgumentException("任务编号格式应为 DEV-001。");
                    taskId = id;
                }
                using (var store = new TaskStore())
                {
                    TaskCompletion completion = null;
                    if (complete)
                    {
                        DateTime completed = DateTime.Today;
                        if (!string.IsNullOrWhiteSpace(input.completedDate) &&
                            !DateTime.TryParseExact(input.completedDate, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                DateTimeStyles.None, out completed))
                            throw new ArgumentException("完成日期格式应为 yyyy-MM-dd。");
                        if (string.IsNullOrWhiteSpace(input.verification))
                            throw new ArgumentException("complete 需要填写实际验证结果及待部署事项。");
                        completion = new TaskCompletion
                        {
                            Project = (input.project ?? "").Trim(),
                            Title = (input.title ?? "").Trim(),
                            Keyword = (input.keyword ?? "").Trim(),
                            Module = (input.module ?? "").Trim(),
                            Description = (input.description ?? "").Trim(),
                            Date = TaskStore.DateText(completed)
                        };
                    }
                    DevelopmentRecord record = store.AppendRecord(taskId, input.eventId.Trim(), input.summary.Trim(),
                        input.verification ?? "", input.repository ?? "", input.reference ?? "", completion);
                    if (complete)
                    {
                        TaskItem task = store.GetTask(record.TaskId);
                        Console.WriteLine(json.Serialize(new
                        {
                            id = record.Id, task = task.Number,
                            status = TaskStore.StatusLabels[(int)task.Status], completedDate = task.Completed
                        }));
                    }
                    else
                        Console.WriteLine(json.Serialize(new
                        {
                            id = record.Id,
                            task = record.TaskId > 0 ? TaskItem.FormatNumber(record.TaskId) : null
                        }));
                }
                return 0;
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine(exception.Message);
                return 1;
            }
        }

        private sealed class WeeklyReportInput
        {
            public string weekStart { get; set; }
            public string title { get; set; }
            public string body { get; set; }
        }

        private sealed class RecordInput
        {
            public string eventId { get; set; }
            public string task { get; set; }
            public string summary { get; set; }
            public string verification { get; set; }
            public string repository { get; set; }
            public string reference { get; set; }
            public string project { get; set; }
            public string title { get; set; }
            public string keyword { get; set; }
            public string module { get; set; }
            public string description { get; set; }
            public string completedDate { get; set; }
        }
    }
}
