using System;
using System.Drawing;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace DevNotes
{
    internal sealed class WeeklyReportsWindow : Form
    {
        private readonly TaskStore store;
        private readonly ListBox weeks = new ListBox { Dock = DockStyle.Fill, AccessibleName = "周报列表" };
        private readonly RichTextBox preview = new RichTextBox
        {
            Dock = DockStyle.Fill, ReadOnly = true, BackColor = Color.White, ForeColor = Ui.Ink,
            BorderStyle = BorderStyle.None, DetectUrls = false, Font = new Font(Ui.Body.FontFamily, 10.5f),
            ScrollBars = RichTextBoxScrollBars.Vertical, AccessibleName = "周报正文"
        };
        private WeeklyReport selected;

        internal WeeklyReportsWindow(TaskStore store)
        {
            this.store = store;
            Text = "周报";
            ClientSize = new Size(910, 600);
            MinimumSize = new Size(680, 400);
            StartPosition = FormStartPosition.CenterParent;
            Font = Ui.Body;
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = Ui.Surface;
            ForeColor = Ui.Ink;
            ShowInTaskbar = false;

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Padding = new Padding(16, 0, 16, 14) };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 228));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.Controls.Add(new Label { Text = "周报", Font = Ui.Heading, AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
            weeks.BorderStyle = BorderStyle.None;
            weeks.IntegralHeight = false;
            weeks.BackColor = Ui.Rail;
            weeks.ForeColor = Ui.RailText;
            weeks.DrawMode = DrawMode.OwnerDrawFixed;
            weeks.ItemHeight = 68;
            weeks.DrawItem += (sender, args) =>
            {
                if (args.Index < 0)
                    return;
                var report = (WeeklyReport)weeks.Items[args.Index];
                bool active = (args.State & DrawItemState.Selected) != 0;
                using (var brush = new SolidBrush(active ? Ui.RailActive : Ui.Rail))
                    args.Graphics.FillRectangle(brush, args.Bounds);
                Rectangle line = args.Bounds;
                line.Inflate(-12, -6);
                line.Height /= 2;
                var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
                string range = report.WeekStart.ToString("yyyy.MM.dd") + "  –  " + report.WeekStart.AddDays(4).ToString("MM.dd");
                TextRenderer.DrawText(args.Graphics, range, Font, line, active ? Ui.Accent : Ui.RailText, flags);
                line.Y += line.Height;
                TextRenderer.DrawText(args.Graphics, report.Title, Font, line, Ui.Ink, flags);
                args.DrawFocusRectangle();
            };
            layout.Controls.Add(weeks, 0, 1);
            layout.Controls.Add(Ui.Paper(preview, 20), 1, 1);
            var actions = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.Right, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
            var close = Ui.Button("关闭", 74);
            close.DialogResult = DialogResult.Cancel;
            CancelButton = close;
            actions.Controls.Add(close);
            var copy = Ui.Button("复制正文", 86, () =>
            {
                if (selected != null)
                    Ui.Run(this, () => Clipboard.SetText(selected.Body));
            });
            var edit = Ui.Button("编辑", 74, () =>
            {
                if (selected != null)
                    EditReport(selected.WeekStart);
            });
            actions.Controls.Add(copy);
            actions.Controls.Add(edit);
            actions.Controls.Add(Ui.Button("新建周报…", 102, () => EditReport(null), true));
            layout.Controls.Add(actions, 1, 0);
            Controls.Add(layout);

            weeks.SelectedIndexChanged += (sender, args) =>
            {
                var entry = weeks.SelectedItem as WeeklyReport;
                selected = null;
                preview.Clear();
                copy.Enabled = edit.Enabled = false;
                if (entry == null)
                    return;
                Ui.Run(this, () =>
                {
                    selected = store.GetWeeklyReport(entry.WeekStart);
                    if (selected != null)
                    {
                        ShowReport(selected.Body);
                        copy.Enabled = edit.Enabled = true;
                    }
                });
            };
            weeks.DoubleClick += (sender, args) => edit.PerformClick();
            RefreshReports(null);
            copy.Enabled = edit.Enabled = selected != null;
            Activated += (sender, args) =>
            {
                if (Enabled)
                    Ui.Run(this, () => RefreshReports(selected == null ? (DateTime?)null : selected.WeekStart));
            };
        }

        private void ShowReport(string body)
        {
            preview.Clear();
            string source = body.Replace("\r\n", "\n");
            int position = 0;
            using (var bold = new Font(preview.Font, FontStyle.Bold))
            {
                foreach (Match part in Regex.Matches(source, @"(?m)^#{1,6} +(.+)$|\*\*([^*\n]+)\*\*|`([^`\n]+)`"))
                {
                    preview.SelectionFont = preview.Font;
                    preview.SelectionColor = Ui.Ink;
                    preview.AppendText(source.Substring(position, part.Index - position));
                    bool header = part.Groups[1].Success;
                    bool emphasis = part.Groups[2].Success;
                    preview.SelectionFont = header ? Ui.Heading : emphasis ? bold : preview.Font;
                    preview.SelectionColor = header || !emphasis ? Ui.Accent : Ui.Ink;
                    preview.AppendText(part.Groups[header ? 1 : emphasis ? 2 : 3].Value);
                    position = part.Index + part.Length;
                }
            }
            preview.SelectionFont = preview.Font;
            preview.SelectionColor = Ui.Ink;
            preview.AppendText(source.Substring(position));
            preview.Select(0, 0);
            preview.ScrollToCaret();
        }

        private void RefreshReports(DateTime? weekStart)
        {
            var reports = store.ListWeeklyReports();
            weeks.BeginUpdate();
            try
            {
                weeks.Items.Clear();
                weeks.Items.AddRange(reports.ToArray());
                if (reports.Count == 0)
                    preview.Text = "暂无周报。";
                else
                    weeks.SelectedIndex = Math.Max(0, reports.FindIndex(item => item.WeekStart == weekStart));
            }
            finally
            {
                weeks.EndUpdate();
            }
        }

        private void EditReport(DateTime? weekStart)
        {
            Ui.Run(this, () =>
            {
                WeeklyReport report = weekStart.HasValue ? store.GetWeeklyReport(weekStart.Value) : new WeeklyReport
                {
                    WeekStart = WeeklyReport.MondayOf(DateTime.Today), Title = "工作周报", Body = ""
                };
                if (report == null)
                    throw new InvalidOperationException("找不到这份周报。");
                using (var editor = new Form
                {
                    Text = weekStart.HasValue ? "编辑周报" : "新建周报", Icon = Icon,
                    ClientSize = new Size(720, 538), MinimumSize = new Size(560, 370),
                    StartPosition = FormStartPosition.CenterParent, Font = Font, BackColor = Ui.Surface, ForeColor = Ui.Ink,
                    AutoScaleMode = AutoScaleMode.Dpi, ShowInTaskbar = false
                })
                {
                    var fields = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 4, Padding = new Padding(18) };
                    fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 72));
                    fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                    fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
                    fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
                    fields.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                    fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
                    var range = new Label { AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = Ui.Ink, Margin = new Padding(6, 7, 3, 3) };
                    Action<DateTime> showRange = day =>
                    {
                        DateTime monday = WeeklyReport.MondayOf(day);
                        range.Text = TaskStore.DateText(monday) + " 至 " + TaskStore.DateText(monday.AddDays(4));
                    };
                    showRange(report.WeekStart);
                    var dates = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
                    DateTimePicker date = null;
                    if (!weekStart.HasValue)
                    {
                        date = new DateTimePicker
                        {
                            Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy-MM-dd", Value = report.WeekStart,
                            AccessibleName = "周内任一天", Width = 134, Anchor = AnchorStyles.Left
                        };
                        date.ValueChanged += (sender, args) => showRange(date.Value);
                        dates.Controls.Add(date);
                    }
                    dates.Controls.Add(range);
                    fields.Controls.Add(new Label { Text = "所属周", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
                    fields.Controls.Add(dates, 1, 0);
                    var title = new TextBox { Text = report.Title, Anchor = AnchorStyles.Left | AnchorStyles.Right,
                        ForeColor = Ui.Ink, BorderStyle = BorderStyle.FixedSingle, MaxLength = 240, AccessibleName = "周报标题" };
                    fields.Controls.Add(new Label { Text = "标题", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
                    fields.Controls.Add(title, 1, 1);
                    string draft = weekStart.HasValue ? report.Body : "## 本周工作\n\n## 下周待完成\n";
                    var body = new TextBox
                    {
                        Dock = DockStyle.Fill, Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical,
                        MaxLength = 0, AccessibleName = "周报正文", ForeColor = Ui.Ink, BorderStyle = BorderStyle.None,
                        Text = draft.Replace("\r\n", "\n").Replace("\n", "\r\n")
                    };
                    string originalDisplay = body.Text;
                    fields.Controls.Add(new Label { Text = "正文", AutoSize = true, Anchor = AnchorStyles.Top | AnchorStyles.Left }, 0, 2);
                    fields.Controls.Add(Ui.Paper(body, 14), 1, 2);
                    var footer = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
                    var save = Ui.Button("保存", 78, () => Ui.Run(editor, () =>
                    {
                        if (date != null)
                            report.WeekStart = WeeklyReport.MondayOf(date.Value);
                        report.Title = title.Text;
                        if (!weekStart.HasValue || body.Text != originalDisplay)
                            report.Body = body.Text.Replace("\r\n", "\n");
                        store.SaveWeeklyReport(report);
                        editor.DialogResult = DialogResult.OK;
                    }), true);
                    var cancel = Ui.Button("取消", 78);
                    cancel.DialogResult = DialogResult.Cancel;
                    editor.CancelButton = cancel;
                    footer.Controls.Add(save);
                    footer.Controls.Add(cancel);
                    fields.Controls.Add(footer, 1, 3);
                    editor.Controls.Add(fields);
                    if (editor.ShowDialog(this) == DialogResult.OK)
                        RefreshReports(report.WeekStart);
                }
            });
        }

    }
}
