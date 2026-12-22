using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace DevNotes
{
    internal sealed class TaskEditor : Form
    {
        private readonly TaskStore store;
        private readonly TaskItem task;
        private readonly TextBox title = new TextBox { Anchor = AnchorStyles.Left | AnchorStyles.Right,
            Font = Ui.Heading, ForeColor = Ui.Ink, BackColor = Ui.Surface, BorderStyle = BorderStyle.None,
            MaxLength = 240, AccessibleName = "标题" };
        private readonly ComboBox[] metadata = { new ComboBox(), new ComboBox(), new ComboBox() };
        private readonly ComboBox status = Ui.Dropdown();
        private readonly DateTimePicker requested = DatePicker();
        private readonly DateTimePicker due = DatePicker();
        private readonly Label completed = new Label { Anchor = AnchorStyles.Left, AutoSize = true };
        private readonly TextBox description = new TextBox { Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Vertical, AccessibleName = "需求内容" };
        private readonly TextBox notes = new TextBox { Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Vertical, AccessibleName = "备注" };
        private readonly TabControl tabs = new TabControl { Dock = DockStyle.Fill };
        private readonly TabPage attachmentPage = new TabPage("附件") { BackColor = Color.White };
        private readonly ListBox attachments = new ListBox { Dock = DockStyle.Fill, AccessibleName = "附件列表" };
        private readonly List<long> removed = new List<long>();

        internal TaskEditor(TaskStore store, TaskItem task)
        {
            this.store = store;
            this.task = task;
            Text = task.Number + " · 开发便笺";
            StartPosition = FormStartPosition.CenterParent;
            Font = Ui.Body;
            BackColor = Ui.Surface;
            ForeColor = Ui.Ink;
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(736, 588);
            MinimumSize = new Size(620, 500);
            ShowInTaskbar = false;

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(18, 0, 18, 8) };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 60));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
            var header = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = Padding.Empty };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.Controls.Add(new Label { Text = task.Number, ForeColor = Ui.Accent, Font = new Font("Consolas", 10.5f),
                Margin = new Padding(4, 0, 12, 0), AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
            title.Text = task.Title;
            header.Controls.Add(title, 1, 0);
            layout.Controls.Add(header, 0, 0);
            tabs.DrawMode = TabDrawMode.OwnerDrawFixed;
            tabs.SizeMode = TabSizeMode.Fixed;
            tabs.ItemSize = new Size(110, 34);
            tabs.DrawItem += (sender, args) =>
            {
                bool active = tabs.SelectedIndex == args.Index;
                using (var brush = new SolidBrush(active ? Ui.RailActive : Ui.Surface))
                    args.Graphics.FillRectangle(brush, args.Bounds);
                TextRenderer.DrawText(args.Graphics, tabs.TabPages[args.Index].Text, Font, args.Bounds,
                    active ? Ui.Accent : Ui.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                if (tabs.Focused && active)
                    args.DrawFocusRectangle();
            };
            layout.Controls.Add(tabs, 0, 1);
            var footer = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
            var save = Ui.Button("保存", 84, Save, true);
            var cancel = Ui.Button("取消", 84);
            cancel.DialogResult = DialogResult.Cancel;
            footer.Controls.Add(save);
            footer.Controls.Add(cancel);
            CancelButton = cancel;
            layout.Controls.Add(footer, 0, 2);
            Controls.Add(layout);

            var details = new TabPage("任务详情") { BackColor = Color.White };
            tabs.TabPages.Add(details);
            tabs.TabPages.Add(attachmentPage);
            var records = new TabPage("开发记录") { BackColor = Color.White, Padding = new Padding(8) };
            tabs.TabPages.Add(records);
            var recordList = new RecordList { Dock = DockStyle.Fill };
            records.Controls.Add(recordList);
            var refresh = Ui.Button("刷新记录", 94, () => Ui.Run(this, () => recordList.LoadRecords(store.GetRecords(task.Id))));
            var recordFooter = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 36 };
            recordFooter.Controls.Add(refresh);
            records.Controls.Add(recordFooter);
            tabs.SelectedIndexChanged += (sender, args) =>
            {
                if (tabs.SelectedTab == records)
                    Ui.Run(this, () => recordList.LoadRecords(store.GetRecords(task.Id)));
            };

            var fields = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 6, Padding = new Padding(16) };
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 68));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 72));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            for (int index = 0; index < 4; index++)
                fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            fields.RowStyles.Add(new RowStyle(SizeType.Percent, 62));
            fields.RowStyles.Add(new RowStyle(SizeType.Percent, 38));
            details.Controls.Add(fields);

            string[][] suggestions = store.Suggestions();
            string[] metadataLabels = { "提出人", "项目", "模块" };
            string[] metadataValues = { task.Requester, task.Project, task.Module };
            for (int index = 0; index < metadata.Length; index++)
            {
                ComboBox input = metadata[index];
                input.Anchor = AnchorStyles.Left | AnchorStyles.Right;
                input.FlatStyle = FlatStyle.Flat;
                input.BackColor = Ui.Surface;
                input.ForeColor = Ui.Ink;
                input.MaxLength = 120;
                input.Items.AddRange(suggestions[index]);
                input.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
                input.AutoCompleteSource = AutoCompleteSource.ListItems;
                input.Text = metadataValues[index];
                AddField(fields, metadataLabels[index], input, index == 1 ? 2 : 0, index == 2 ? 1 : 0);
            }
            status.BackColor = Ui.Surface;
            status.Items.AddRange(TaskStore.StatusLabels);
            status.SelectedIndex = (int)task.Status;
            completed.Text = task.Completed ?? "—";
            status.SelectedIndexChanged += (sender, args) =>
                completed.Text = status.SelectedIndex == (int)TaskStatus.Done ? task.Completed ?? TaskStore.DateText(DateTime.Today) : "—";
            AddField(fields, "状态", status, 2, 1);

            requested.Value = DateTime.ParseExact(task.Requested, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            due.ShowCheckBox = true;
            if (task.Due != null)
                due.Value = DateTime.ParseExact(task.Due, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            due.Checked = task.Due != null;
            AddField(fields, "提出日期", requested, 0, 2);
            AddField(fields, "截止日期", due, 2, 2);
            AddField(fields, "完成日期", completed, 0, 3);
            description.Text = task.Description;
            notes.Text = task.Notes;
            foreach (TextBox area in new[] { description, notes })
            {
                area.BackColor = Ui.Surface;
                area.ForeColor = Ui.Ink;
                area.BorderStyle = BorderStyle.None;
                area.Margin = new Padding(4, 6, 4, 6);
            }
            AddField(fields, "需求内容", description, 0, 4, 3);
            AddField(fields, "备注", notes, 0, 5, 3);

            var attachmentLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(8) };
            attachmentLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            attachmentLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            attachmentLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            attachmentLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
            actions.Controls.Add(Ui.Button("添加文件…", 94, () =>
            {
                using (var dialog = new OpenFileDialog { Multiselect = true })
                    if (dialog.ShowDialog(this) == DialogResult.OK)
                        AddFiles(dialog.FileNames);
            }));
            actions.Controls.Add(Ui.Button("粘贴截图", 86, PasteImage));
            actions.Controls.Add(Ui.Button("添加链接…", 94, AddLink));
            var openAttachment = Ui.Button("打开 / 另存", 94, OpenAttachment);
            var removeAttachment = Ui.Button("移除", 66, () =>
            {
                var item = attachments.SelectedItem as Attachment;
                if (item == null)
                    return;
                if (item.Id != 0)
                    removed.Add(item.Id);
                attachments.Items.Remove(item);
            });
            openAttachment.Enabled = removeAttachment.Enabled = false;
            actions.Controls.Add(openAttachment);
            actions.Controls.Add(removeAttachment);
            attachmentLayout.Controls.Add(actions, 0, 0);
            attachments.BorderStyle = BorderStyle.None;
            attachments.BackColor = Ui.Surface;
            attachments.ForeColor = Ui.Ink;
            attachments.IntegralHeight = false;
            attachments.Items.AddRange(store.GetAttachments(task.Id).ToArray());
            attachments.SelectedIndexChanged += (sender, args) =>
                openAttachment.Enabled = removeAttachment.Enabled = attachments.SelectedItem != null;
            attachments.DoubleClick += (sender, args) => OpenAttachment();
            attachments.AllowDrop = true;
            attachments.DragEnter += (sender, args) =>
                args.Effect = args.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            attachments.DragDrop += (sender, args) =>
            {
                var paths = args.Data.GetData(DataFormats.FileDrop) as string[];
                if (paths != null)
                    AddFiles(paths);
            };
            attachmentLayout.Controls.Add(attachments, 0, 1);
            attachmentLayout.Controls.Add(new Label { Text = "可拖入文件或按 Ctrl+V 粘贴截图。单个附件最多 20 MB。", AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = Ui.Muted }, 0, 2);
            attachmentPage.Controls.Add(attachmentLayout);
            ActiveControl = tabs;
        }

        private static DateTimePicker DatePicker()
        {
            return new DateTimePicker
            {
                Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy-MM-dd", Anchor = AnchorStyles.Left | AnchorStyles.Right
            };
        }

        private static void AddField(TableLayoutPanel layout, string label, Control control, int column, int row, int span = 1)
        {
            control.AccessibleName = label;
            layout.Controls.Add(new Label { Text = label, AutoSize = true, ForeColor = Ui.Muted,
                Anchor = control is TextBox && ((TextBox)control).Multiline ? AnchorStyles.Top | AnchorStyles.Left : AnchorStyles.Left,
                Margin = new Padding(3, 7, 3, 3) }, column, row);
            layout.Controls.Add(control, column + 1, row);
            if (span > 1)
                layout.SetColumnSpan(control, span);
        }

        private void Save()
        {
            Ui.Run(this, () =>
            {
                string value = title.Text.Trim();
                if (value.Length == 0)
                {
                    tabs.SelectedIndex = 0;
                    title.Focus();
                    throw new ArgumentException("请输入任务标题。");
                }
                task.Title = value;
                task.Requester = metadata[0].Text.Trim();
                task.Project = metadata[1].Text.Trim();
                task.Module = metadata[2].Text.Trim();
                task.Description = description.Text;
                task.Notes = notes.Text;
                task.Status = (TaskStatus)status.SelectedIndex;
                task.Requested = TaskStore.DateText(requested.Value);
                task.Due = due.Checked ? TaskStore.DateText(due.Value) : null;
                store.SaveTask(task, attachments.Items.Cast<Attachment>().Where(item => item.Id == 0).ToList(), removed);
                DialogResult = DialogResult.OK;
            });
        }

        private void AddFiles(string[] paths)
        {
            Ui.Run(this, () =>
            {
                foreach (string path in paths)
                {
                    using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                    using (var reader = new BinaryReader(file))
                    {
                        if (file.Length > TaskStore.MaxAttachmentBytes)
                            throw new ArgumentException(Path.GetFileName(path) + " 超过 20 MB。");
                        attachments.Items.Add(new Attachment { Name = Path.GetFileName(path), Data = reader.ReadBytes((int)file.Length) });
                    }
                }
            });
        }

        private void PasteImage()
        {
            Ui.Run(this, () =>
            {
                using (Image image = Clipboard.GetImage())
                {
                    if (image == null)
                        throw new InvalidOperationException("剪贴板中没有图片。");
                    using (var output = new MemoryStream())
                    {
                        image.Save(output, ImageFormat.Png);
                        if (output.Length > TaskStore.MaxAttachmentBytes)
                            throw new ArgumentException("截图超过 20 MB。");
                        attachments.Items.Add(new Attachment { Name = "截图-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".png", Data = output.ToArray() });
                    }
                }
            });
        }

        private void AddLink()
        {
            Ui.Run(this, () =>
            {
                using (var dialog = new Form
                {
                    Text = "添加需求链接", Icon = Icon, ClientSize = new Size(430, 102), Font = Font, StartPosition = FormStartPosition.CenterParent,
                    FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false
                })
                {
                    var input = new TextBox { Location = new Point(12, 14), Width = 406, AccessibleName = "链接地址" };
                    var confirm = Ui.Button("添加", 84, null, true);
                    confirm.Location = new Point(334, 54);
                    dialog.Controls.Add(input);
                    dialog.Controls.Add(confirm);
                    dialog.AcceptButton = confirm;
                    Uri address = null;
                    confirm.Click += (sender, args) =>
                    {
                        if (Uri.TryCreate(input.Text.Trim(), UriKind.Absolute, out address) &&
                            (address.Scheme == Uri.UriSchemeHttps || address.Scheme == Uri.UriSchemeHttp) &&
                            !string.IsNullOrWhiteSpace(address.Host))
                            dialog.DialogResult = DialogResult.OK;
                        else
                            MessageBox.Show(dialog, "请输入有效的 HTTP 或 HTTPS 链接。", dialog.Text);
                    };
                    if (dialog.ShowDialog(this) == DialogResult.OK)
                        attachments.Items.Add(new Attachment { Name = address.AbsoluteUri, Url = address.AbsoluteUri });
                }
            });
        }

        private void OpenAttachment()
        {
            var item = attachments.SelectedItem as Attachment;
            if (item == null)
                return;
            Ui.Run(this, () =>
            {
                if (item.Url != null)
                {
                    Process.Start(new ProcessStartInfo(item.Url) { UseShellExecute = true });
                    return;
                }
                using (var dialog = new SaveFileDialog { Title = "另存附件", FileName = item.Name, AddExtension = false })
                    if (dialog.ShowDialog(this) == DialogResult.OK)
                        File.WriteAllBytes(dialog.FileName, item.Data ?? store.ReadAttachment(item.Id));
            });
        }

        protected override bool ProcessCmdKey(ref Message message, Keys keys)
        {
            if (tabs.SelectedTab == attachmentPage && keys == (Keys.Control | Keys.V))
            {
                PasteImage();
                return true;
            }
            if (keys == (Keys.Control | Keys.S))
            {
                Save();
                return true;
            }
            return base.ProcessCmdKey(ref message, keys);
        }
    }

    internal sealed class RecordList : UserControl
    {
        private readonly ListBox list = new ListBox { Dock = DockStyle.Fill, AccessibleName = "开发记录列表" };
        private readonly RichTextBox detail = new RichTextBox
        {
            Dock = DockStyle.Fill, ReadOnly = true, DetectUrls = true, BackColor = Color.White, AccessibleName = "开发记录详情"
        };

        internal DevelopmentRecord Selected { get { return list.SelectedItem as DevelopmentRecord; } }
        internal event EventHandler SelectionChanged;

        internal RecordList()
        {
            BackColor = Ui.Surface;
            list.BorderStyle = BorderStyle.None;
            list.IntegralHeight = false;
            list.ForeColor = Ui.Ink;
            detail.BorderStyle = BorderStyle.None;
            detail.ForeColor = Ui.Ink;
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 42));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 58));
            layout.Controls.Add(Ui.Paper(list, 10), 0, 0);
            layout.Controls.Add(Ui.Paper(detail, 12), 0, 1);
            Controls.Add(layout);
            list.FormattingEnabled = true;
            list.Format += (sender, args) =>
            {
                var record = (DevelopmentRecord)args.ListItem;
                args.Value = DisplayTime(record) + "   " + record.Summary.Split(new[] { '\r', '\n' }, 2)[0];
            };
            list.SelectedIndexChanged += (sender, args) =>
            {
                DevelopmentRecord record = Selected;
                detail.Text = record == null ? "" : DisplayTime(record) + Environment.NewLine + Environment.NewLine +
                    string.Join(Environment.NewLine + Environment.NewLine, new[]
                    {
                        record.Summary,
                        string.IsNullOrWhiteSpace(record.Verification) ? null : "验证结果" + Environment.NewLine + record.Verification,
                        string.IsNullOrWhiteSpace(record.Repository) ? null : "项目目录" + Environment.NewLine + record.Repository,
                        string.IsNullOrWhiteSpace(record.Reference) ? null : "提交或 PR" + Environment.NewLine + record.Reference
                    }.Where(value => value != null));
                if (SelectionChanged != null)
                    SelectionChanged(this, EventArgs.Empty);
            };
            detail.LinkClicked += (sender, args) =>
            {
                Uri address;
                if (Uri.TryCreate(args.LinkText, UriKind.Absolute, out address) &&
                    (address.Scheme == Uri.UriSchemeHttps || address.Scheme == Uri.UriSchemeHttp))
                    Ui.Run(this, () => Process.Start(new ProcessStartInfo(address.AbsoluteUri) { UseShellExecute = true }));
            };
        }

        internal void LoadRecords(List<DevelopmentRecord> records)
        {
            list.Items.Clear();
            list.Items.AddRange(records.ToArray());
            if (list.Items.Count > 0)
                list.SelectedIndex = 0;
            else
                detail.Text = "暂无开发记录。";
        }

        private static string DisplayTime(DevelopmentRecord record)
        {
            return DateTimeOffset.Parse(record.Created, CultureInfo.InvariantCulture).ToLocalTime().ToString("yyyy-MM-dd HH:mm");
        }
    }

    internal sealed class RecordInbox : Form
    {
        internal RecordInbox(TaskStore store)
        {
            Text = "待归类开发记录";
            ClientSize = new Size(660, 420);
            MinimumSize = new Size(540, 300);
            StartPosition = FormStartPosition.CenterParent;
            Font = Ui.Body;
            ForeColor = Ui.Ink;
            BackColor = Ui.Surface;
            AutoScaleMode = AutoScaleMode.Dpi;
            ShowInTaskbar = false;

            var records = new RecordList { Dock = DockStyle.Fill };
            var tasks = Ui.Dropdown();
            tasks.AccessibleName = "归入任务";
            tasks.FormattingEnabled = true;
            tasks.Format += (sender, args) =>
            {
                var task = (TaskItem)args.ListItem;
                args.Value = task.Number + "  " + task.Title;
            };
            tasks.Items.AddRange(store.FindTasks(TaskView.All, null, null, null, null).ToArray());
            tasks.DropDownWidth = 470;
            var assign = Ui.Button("归入任务", 86, () =>
            {
                if (records.Selected == null || tasks.SelectedItem == null)
                    return;
                Ui.Run(this, () =>
                {
                    store.AssignRecord(records.Selected.Id, ((TaskItem)tasks.SelectedItem).Id);
                    records.LoadRecords(store.GetRecords(null));
                });
            }, true);
            assign.Enabled = false;
            records.SelectionChanged += (sender, args) => assign.Enabled = records.Selected != null && tasks.SelectedItem != null;
            tasks.SelectedIndexChanged += (sender, args) => assign.Enabled = records.Selected != null && tasks.SelectedItem != null;
            var footer = new TableLayoutPanel { Dock = DockStyle.Bottom, ColumnCount = 3, Height = 44 };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            footer.Controls.Add(tasks, 0, 0);
            footer.Controls.Add(assign, 1, 0);
            footer.Controls.Add(Ui.Button("刷新", 72, () => Ui.Run(this, () => records.LoadRecords(store.GetRecords(null)))), 2, 0);
            var heading = new Label { Text = Text, Font = Ui.Heading, Height = 48, Dock = DockStyle.Top, TextAlign = ContentAlignment.MiddleLeft };
            Padding = new Padding(16, 4, 16, 10);
            Controls.Add(records);
            Controls.Add(heading);
            Controls.Add(footer);
            records.LoadRecords(store.GetRecords(null));
        }
    }
}
