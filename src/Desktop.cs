using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DevNotes
{
    internal static class Desktop
    {
        [STAThread]
        public static void Main()
        {
            SetProcessDpiAwarenessContext(new IntPtr(-4));
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                using (var store = new TaskStore())
                using (var icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath))
                using (var form = new MainWindow(store, icon))
                    Application.Run(form);
            }
            catch (Exception exception)
            {
                MessageBox.Show(exception.Message, "开发便笺", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        [DllImport("user32.dll")]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    }

    internal sealed class MainWindow : Form
    {
        private const int HotKeyId = 1;
        private const int HotKeyMessage = 0x0312;
        private readonly TaskStore store;
        private readonly TextBox quick = new TextBox { Dock = DockStyle.Fill, AccessibleName = "新任务标题", MaxLength = 240 };
        private readonly TextBox search = new TextBox { Dock = DockStyle.Fill, AccessibleName = "搜索任务" };
        private readonly Button[] views = new Button[5];
        private TaskView currentView;
        private readonly Label heading = new Label { AutoSize = true, Anchor = AnchorStyles.Left };
        private readonly Label empty = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Ui.Muted };
        private readonly ComboBox[] filters = { Ui.Dropdown(), Ui.Dropdown(), Ui.Dropdown() };
        private readonly DataGridView grid = new DataGridView();
        private readonly Label taskCount = new Label { AutoSize = true };
        private readonly Label shortcut = new Label { AutoSize = true };
        private readonly Button inbox = Ui.Navigation("待归类", "\uE715");
        private readonly NotifyIcon tray;
        private readonly Timer refreshTimer = new Timer { Interval = 3000 };
        private bool exitRequested;
        private bool updatingFilters;
        private bool hotKeyRegistered;
        private bool editing;
        private long dataVersion;
        private DateTime lastDay;

        internal MainWindow(TaskStore store, Icon icon)
        {
            this.store = store;
            Text = "开发便笺";
            Icon = icon;
            Font = Ui.Body;
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = Color.White;
            ForeColor = Ui.Ink;
            ClientSize = new Size(914, 578);
            MinimumSize = new Size(750, 496);
            StartPosition = FormStartPosition.CenterScreen;

            var sidebar = new TableLayoutPanel
            {
                Dock = DockStyle.Left, Width = 164, BackColor = Ui.Rail, ForeColor = Ui.Ink,
                ColumnCount = 1, RowCount = 11, Padding = new Padding(12, 0, 12, 12)
            };
            sidebar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute, 78));
            var brand = new Label
            {
                Text = Text, Font = Ui.Heading, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(36, 0, 0, 0), Margin = Padding.Empty
            };
            brand.Paint += (sender, args) =>
            {
                int size = brand.Padding.Left * 2 / 3;
                args.Graphics.DrawIcon(Icon, new Rectangle((brand.Padding.Left - size) / 2, (brand.Height - size) / 2, size, size));
            };
            sidebar.Controls.Add(brand, 0, 0);
            string[] labels = { "未完成", "今天及逾期", "等待中", "本周完成", "全部任务" };
            string[] symbols = { "\uE8FD", "\uE787", "\uE823", "\uE73E", "\uE8A9" };
            for (int index = 0; index < labels.Length; index++)
            {
                TaskView target = (TaskView)index;
                Button item = Ui.Navigation(labels[index], symbols[index]);
                item.Click += (sender, args) =>
                {
                    currentView = target;
                    TryRefresh(false);
                };
                views[index] = item;
                sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
                sidebar.Controls.Add(item, 0, index + 1);
            }
            sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            sidebar.Controls.Add(new Panel { Height = 1, Anchor = AnchorStyles.Left | AnchorStyles.Right,
                Margin = new Padding(10, 0, 10, 0), BackColor = Ui.Line }, 0, 6);
            sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            sidebar.Controls.Add(inbox, 0, 7);
            sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            var weekly = Ui.Navigation("周报", "\uE8A5");
            weekly.Click += (sender, args) => Ui.Run(this, () =>
            {
                using (var reports = new WeeklyReportsWindow(store) { Icon = Icon })
                    reports.ShowDialog(this);
            });
            sidebar.Controls.Add(weekly, 0, 8);
            sidebar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            var backup = Ui.Navigation("备份数据", "\uE74E");
            backup.Click += (sender, args) => Backup();
            sidebar.Controls.Add(backup, 0, 10);

            var page = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(24, 0, 24, 8) };
            page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 78));
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
            page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));

            var header = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, Margin = Padding.Empty };
            header.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 218));
            heading.Font = new Font(Font.FontFamily, 17, FontStyle.Bold);
            heading.Margin = Padding.Empty;
            header.Controls.Add(heading, 0, 0);
            header.Controls.Add(taskCount, 1, 0);
            var searchBox = Ui.Input(search, "\uE721", "搜索任务或编号");
            searchBox.Margin = new Padding(0, 21, 0, 21);
            header.Controls.Add(searchBox, 2, 0);
            page.Controls.Add(header, 0, 0);

            var capture = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = Padding.Empty };
            capture.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            capture.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            capture.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 106));
            capture.Controls.Add(Ui.Input(quick, "\uE710", "输入新任务，按回车添加"), 0, 0);
            var add = Ui.Button("添加任务", 96, AddQuick, true);
            add.Dock = DockStyle.Fill;
            add.Margin = new Padding(10, 0, 0, 0);
            capture.Controls.Add(add, 1, 0);
            quick.KeyDown += (sender, args) =>
            {
                if (args.KeyCode != Keys.Enter)
                    return;
                args.SuppressKeyPress = true;
                AddQuick();
            };
            page.Controls.Add(capture, 0, 1);

            var filterBar = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, Margin = Padding.Empty };
            filterBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 54));
            filterBar.Controls.Add(new Label { Text = "筛选", AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = Ui.Muted }, 0, 0);
            for (int index = 0; index < filters.Length; index++)
            {
                filterBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / filters.Length));
                filters[index].Margin = new Padding(10, 0, 0, 0);
                filters[index].BackColor = Ui.Surface;
                filterBar.Controls.Add(filters[index], index + 1, 0);
                filters[index].SelectedIndexChanged += (sender, args) =>
                {
                    if (!updatingFilters)
                        TryRefresh(false);
                };
            }
            page.Controls.Add(filterBar, 0, 2);

            grid.Dock = DockStyle.Fill;
            grid.Margin = Padding.Empty;
            grid.BackgroundColor = Color.White;
            grid.BorderStyle = BorderStyle.None;
            grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            grid.GridColor = Ui.Line;
            grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            grid.EnableHeadersVisualStyles = false;
            grid.ColumnHeadersDefaultCellStyle.BackColor = Ui.Surface;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = Ui.Muted;
            grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Ui.Surface;
            grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = Ui.Muted;
            grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(6, 0, 0, 0);
            grid.ColumnHeadersHeight = 36;
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            grid.DefaultCellStyle.Padding = new Padding(6, 0, 0, 0);
            grid.DefaultCellStyle.SelectionBackColor = Ui.Selected;
            grid.DefaultCellStyle.SelectionForeColor = Ui.Ink;
            grid.DefaultCellStyle.ForeColor = Ui.Ink;
            grid.RowTemplate.Height = 44;
            grid.RowHeadersVisible = false;
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.AllowUserToResizeRows = false;
            grid.ReadOnly = true;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.MultiSelect = false;
            foreach (var column in new[] { Tuple.Create("编号", 84), Tuple.Create("任务", 180), Tuple.Create("项目", 112),
                                           Tuple.Create("状态", 82), Tuple.Create("截止日期", 102), Tuple.Create("完成日期", 102) })
            {
                grid.Columns.Add(new DataGridViewTextBoxColumn
                {
                    HeaderText = column.Item1, Width = column.Item2, SortMode = DataGridViewColumnSortMode.NotSortable
                });
            }
            grid.Columns[1].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            grid.Columns[1].MinimumWidth = 100;
            grid.Columns[0].DefaultCellStyle.ForeColor = Ui.Muted;
            grid.Columns[0].DefaultCellStyle.Font = new Font("Consolas", 9.5f);
            grid.Columns[3].HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
            grid.Columns[3].HeaderCell.Style.Padding = Padding.Empty;
            grid.Columns[3].MinimumWidth = 74;
            grid.CellPainting += PaintStatus;
            grid.CellDoubleClick += (sender, args) => { if (args.RowIndex >= 0) EditSelected(); };
            grid.KeyDown += (sender, args) =>
            {
                if (args.KeyCode != Keys.Enter)
                    return;
                args.SuppressKeyPress = true;
                EditSelected();
            };
            var list = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            list.Controls.Add(empty);
            list.Controls.Add(grid);
            page.Controls.Add(list, 0, 3);

            var footer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, Margin = Padding.Empty };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            taskCount.Anchor = shortcut.Anchor = AnchorStyles.Left;
            taskCount.ForeColor = shortcut.ForeColor = Ui.Muted;
            taskCount.Margin = new Padding(10, 6, 0, 0);
            footer.Controls.Add(shortcut, 0, 0);
            var copyNumber = Ui.Button("复制编号", 84, () =>
            {
                if (grid.CurrentRow != null)
                    Ui.Run(this, () => Clipboard.SetText(TaskItem.FormatNumber((long)grid.CurrentRow.Tag)));
            });
            var edit = Ui.Button("打开任务", 92, EditSelected, true);
            grid.CurrentCellChanged += (sender, args) => edit.Enabled = copyNumber.Enabled = grid.CurrentRow != null;
            footer.Controls.Add(copyNumber, 1, 0);
            footer.Controls.Add(edit, 2, 0);
            page.Controls.Add(footer, 0, 4);
            Controls.Add(page);
            Controls.Add(sidebar);

            inbox.Click += (sender, args) =>
            {
                Ui.Run(this, () =>
                {
                    using (var dialog = new RecordInbox(store) { Icon = Icon })
                        dialog.ShowDialog(this);
                    RefreshTasks(true);
                });
            };
            search.TextChanged += (sender, args) => TryRefresh(false);

            var menu = new ContextMenuStrip();
            menu.Items.Add("打开便笺", null, (sender, args) => ShowCapture());
            menu.Items.Add("退出", null, (sender, args) => { exitRequested = true; Close(); });
            tray = new NotifyIcon { Icon = Icon, Text = Text, ContextMenuStrip = menu, Visible = true };
            tray.DoubleClick += (sender, args) => ShowCapture();

            refreshTimer.Tick += (sender, args) =>
            {
                if (Visible && !editing && Enabled)
                    Ui.Run(this, () =>
                    {
                        if (dataVersion != store.DataVersion || lastDay != DateTime.Today)
                            RefreshTasks(true);
                    });
            };
            Shown += (sender, args) =>
            {
                hotKeyRegistered = RegisterHotKey(Handle, HotKeyId, 0x4003, (uint)Keys.N);
                shortcut.Text = "Ctrl+Alt+N 快速录入";
                if (!hotKeyRegistered)
                {
                    hotKeyRegistered = RegisterHotKey(Handle, HotKeyId, 0x4007, (uint)Keys.N);
                    shortcut.Text = hotKeyRegistered ? "Ctrl+Alt+Shift+N 快速录入" : "快捷键已被占用，可从托盘打开";
                }
                quick.Focus();
                refreshTimer.Start();
            };
            Activated += (sender, args) => { if (Visible && !editing) TryRefresh(true); };
            RefreshTasks(true);
            edit.Enabled = copyNumber.Enabled = grid.CurrentRow != null;
        }

        private void AddQuick()
        {
            string title = quick.Text.Trim();
            if (title.Length == 0)
            {
                quick.Focus();
                return;
            }
            Ui.Run(this, () =>
            {
                long id = store.SaveTask(new TaskItem { Title = title, Requested = TaskStore.DateText(DateTime.Today) }, null, null);
                quick.Clear();
                search.Clear();
                foreach (ComboBox filter in filters)
                    filter.SelectedIndex = 0;
                currentView = TaskView.Open;
                RefreshTasks(true, id);
                quick.Focus();
            });
        }

        private static void PaintStatus(object sender, DataGridViewCellPaintingEventArgs args)
        {
            if (args.RowIndex < 0 || args.ColumnIndex != 3 || args.Value == null)
                return;
            string label = args.Value.ToString();
            Color ink = Color.FromArgb(73, 92, 118);
            Color fill = Color.FromArgb(235, 240, 248);
            switch ((TaskStatus)Array.IndexOf(TaskStore.StatusLabels, label))
            {
                case TaskStatus.InProgress:
                    ink = Color.FromArgb(43, 87, 174);
                    fill = Color.FromArgb(227, 238, 255);
                    break;
                case TaskStatus.Waiting:
                    ink = Color.FromArgb(149, 86, 11);
                    fill = Color.FromArgb(255, 241, 209);
                    break;
                case TaskStatus.Done:
                    ink = Ui.Accent;
                    fill = Ui.RailActive;
                    break;
            }
            args.PaintBackground(args.ClipBounds, true);
            Rectangle badge = args.CellBounds;
            badge.Inflate(-badge.Width / 9, -badge.Height / 5);
            using (var brush = new SolidBrush(fill))
                args.Graphics.FillRectangle(brush, badge);
            TextRenderer.DrawText(args.Graphics, label, args.CellStyle.Font, badge, ink,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            args.Handled = true;
        }

        private void EditSelected()
        {
            if (grid.CurrentRow == null)
                return;
            long id = (long)grid.CurrentRow.Tag;
            Ui.Run(this, () =>
            {
                editing = true;
                try
                {
                    using (var dialog = new TaskEditor(store, store.GetTask(id)) { Icon = Icon })
                        dialog.ShowDialog(this);
                }
                finally
                {
                    editing = false;
                }
                RefreshTasks(true, id);
            });
        }

        private void TryRefresh(bool reloadFilters)
        {
            Ui.Run(this, () => RefreshTasks(reloadFilters));
        }

        private void RefreshTasks(bool reloadFilters, long selection = 0)
        {
            dataVersion = store.DataVersion;
            lastDay = DateTime.Today;
            if (reloadFilters)
            {
                string[][] suggestions = store.Suggestions();
                string[] labels = { "所有提出人", "所有项目", "所有模块" };
                updatingFilters = true;
                try
                {
                    for (int index = 0; index < filters.Length; index++)
                    {
                        ComboBox filter = filters[index];
                        string selected = filter.SelectedIndex > 0 ? (string)filter.SelectedItem : null;
                        filter.Items.Clear();
                        filter.AccessibleName = labels[index];
                        filter.Items.Add(labels[index]);
                        filter.Items.AddRange(suggestions[index]);
                        int previous = Array.IndexOf(suggestions[index], selected);
                        filter.SelectedIndex = previous + 1;
                    }
                }
                finally
                {
                    updatingFilters = false;
                }
            }
            var selectedFilters = filters.Select(filter => filter.SelectedIndex > 0 ? (string)filter.SelectedItem : null).ToArray();
            var tasks = store.FindTasks(currentView, search.Text, selectedFilters[0], selectedFilters[1], selectedFilters[2]);
            heading.Text = views[(int)currentView].Text;
            foreach (Button item in views)
            {
                bool active = item == views[(int)currentView];
                item.BackColor = active ? Ui.RailActive : Ui.Rail;
                item.ForeColor = active ? Ui.Accent : Ui.RailText;
            }
            if (selection == 0 && grid.CurrentRow != null)
                selection = (long)grid.CurrentRow.Tag;
            grid.Rows.Clear();
            grid.Columns[5].Visible = tasks.Any(task => task.Completed != null);
            grid.Columns[4].Visible = !grid.Columns[5].Visible || tasks.Any(task => task.Due != null);
            string today = TaskStore.DateText(lastDay);
            foreach (TaskItem task in tasks)
            {
                int index = grid.Rows.Add(task.Number, task.Title, task.Project, TaskStore.StatusLabels[(int)task.Status],
                    task.Due ?? "—", task.Completed ?? "—");
                grid.Rows[index].Tag = task.Id;
                if (task.Status != TaskStatus.Done && task.Due != null && string.CompareOrdinal(task.Due, today) < 0)
                {
                    var deadline = grid.Rows[index].Cells[4];
                    deadline.Style.ForeColor = deadline.Style.SelectionForeColor = Color.FromArgb(183, 57, 45);
                    deadline.ToolTipText = "已逾期";
                }
                grid.Rows[index].Cells[1].ToolTipText = task.Title;
                if (task.Id == selection)
                    grid.CurrentCell = grid.Rows[index].Cells[1];
            }
            empty.Visible = tasks.Count == 0;
            empty.Text = search.TextLength > 0 || selectedFilters.Any(value => value != null) ? "没有符合条件的任务" : "当前视图暂无任务";
            taskCount.Text = tasks.Count + " 条任务";
            int count = store.UnassignedCount();
            inbox.Text = count == 0 ? "待归类" : "待归类 (" + count + ")";
        }

        private void Backup()
        {
            using (var dialog = new SaveFileDialog
            {
                Title = "备份任务、记录、周报与附件", Filter = "SQLite 备份|*.sqlite3",
                FileName = "开发便笺-" + TaskStore.DateText(DateTime.Today) + ".sqlite3"
            })
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    Ui.Run(this, () => { store.Backup(dialog.FileName); MessageBox.Show(this, "备份已保存。", Text); });
        }

        private void ShowCapture()
        {
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
            quick.Focus();
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == HotKeyMessage && message.WParam.ToInt32() == HotKeyId && !editing && Enabled)
                ShowCapture();
            base.WndProc(ref message);
        }

        protected override void OnFormClosing(FormClosingEventArgs args)
        {
            if (!exitRequested && args.CloseReason == CloseReason.UserClosing)
            {
                args.Cancel = true;
                Hide();
            }
            base.OnFormClosing(args);
        }

        protected override void OnFormClosed(FormClosedEventArgs args)
        {
            refreshTimer.Dispose();
            if (hotKeyRegistered)
                UnregisterHotKey(Handle, HotKeyId);
            tray.Visible = false;
            tray.ContextMenuStrip.Dispose();
            tray.Dispose();
            base.OnFormClosed(args);
        }

        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr window, int id);
    }

    internal static class Ui
    {
        internal static readonly Font Body = new Font("Microsoft YaHei UI", 9.5f);
        internal static readonly Font Heading = new Font("Microsoft YaHei UI", 13, FontStyle.Bold);
        internal static readonly Font Symbol = new Font("Segoe MDL2 Assets", 12);
        internal static readonly Color Surface = Color.FromArgb(247, 248, 250);
        internal static readonly Color Ink = Color.FromArgb(36, 38, 50);
        internal static readonly Color Muted = Color.FromArgb(98, 104, 120);
        internal static readonly Color Rail = Color.FromArgb(241, 242, 246);
        internal static readonly Color RailText = Color.FromArgb(68, 74, 90);
        internal static readonly Color RailActive = Color.FromArgb(226, 229, 255);
        internal static readonly Color Accent = Color.FromArgb(73, 77, 197);
        internal static readonly Color Selected = Color.FromArgb(240, 241, 255);
        internal static readonly Color Line = Color.FromArgb(223, 225, 234);

        internal static Button Navigation(string label, string symbol)
        {
            var item = new Button
            {
                Text = label, Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 2),
                BackColor = Rail, ForeColor = RailText, Padding = new Padding(36, 0, 0, 0),
                TextAlign = ContentAlignment.MiddleLeft, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand
            };
            item.FlatAppearance.BorderSize = 0;
            item.FlatAppearance.MouseOverBackColor = Color.FromArgb(232, 234, 244);
            item.FlatAppearance.MouseDownBackColor = RailActive;
            item.Paint += (sender, args) => TextRenderer.DrawText(args.Graphics, symbol, Symbol,
                new Rectangle(0, 0, item.Padding.Left, item.Height), item.ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return item;
        }

        internal static Control Input(TextBox input, string symbol, string hint)
        {
            var field = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = 2,
                Padding = new Padding(1, 1, 8, 1), BackColor = Surface
            };
            field.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 36));
            field.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            field.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var icon = new Label { Text = symbol, Font = Symbol, Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter, ForeColor = Accent, Margin = Padding.Empty };
            field.Controls.Add(icon, 0, 0);
            input.Dock = DockStyle.None;
            input.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            input.BackColor = Surface;
            input.ForeColor = Ink;
            input.BorderStyle = BorderStyle.None;
            input.HandleCreated += (sender, args) => SendMessage(input.Handle, 0x1501, new IntPtr(1), hint);
            input.GotFocus += (sender, args) => field.Invalidate();
            input.LostFocus += (sender, args) => field.Invalidate();
            field.Controls.Add(input, 1, 0);
            icon.Click += (sender, args) => input.Focus();
            field.Click += (sender, args) => input.Focus();
            field.Paint += (sender, args) => ControlPaint.DrawBorder(args.Graphics, field.ClientRectangle,
                input.Focused ? Accent : Line, ButtonBorderStyle.Solid);
            return field;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr parameter, string text);

        internal static Panel Paper(Control content, int padding)
        {
            var panel = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(padding) };
            panel.Controls.Add(content);
            return panel;
        }

        internal static ComboBox Dropdown()
        {
            return new ComboBox { Anchor = AnchorStyles.Left | AnchorStyles.Right, DropDownStyle = ComboBoxStyle.DropDownList,
                FlatStyle = FlatStyle.Flat, BackColor = Color.White, ForeColor = Ink };
        }

        internal static Button Button(string label, int width, Action click = null, bool primary = false)
        {
            var button = new Button
            {
                Text = label, Width = width, Height = 30, Anchor = AnchorStyles.Right, FlatStyle = FlatStyle.Flat,
                BackColor = primary ? Accent : Color.White, Cursor = Cursors.Hand,
                ForeColor = primary ? Color.White : Ink, UseVisualStyleBackColor = false
            };
            button.FlatAppearance.BorderColor = primary ? Accent : Line;
            button.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(60, 64, 177) : Selected;
            button.FlatAppearance.MouseDownBackColor = primary ? Color.FromArgb(49, 52, 149) : Line;
            button.EnabledChanged += (sender, args) =>
            {
                button.BackColor = button.Enabled ? (primary ? Accent : Color.White) : Surface;
                button.FlatAppearance.BorderColor = button.Enabled && primary ? Accent : Line;
            };
            if (click != null)
                button.Click += (sender, args) => click();
            return button;
        }

        internal static void Run(IWin32Window owner, Action action)
        {
            try { action(); }
            catch (Exception exception)
            {
                MessageBox.Show(owner, exception.Message, "开发便笺", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}
