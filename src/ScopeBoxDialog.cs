using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using NamingUtils = Autodesk.Revit.DB.NamingUtils;

namespace RevitScopeBoxCopy
{
    internal sealed class ScopeBoxDialog : Form
    {
        private const int CopyColumn = 0;
        private const int NameColumn = 3;
        private readonly ComboBox linkFilter = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 320 };
        private readonly DataGridView grid = new DataGridView
        {
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            Dock = DockStyle.Fill,
            EditMode = DataGridViewEditMode.EditOnEnter,
            RowHeadersVisible = false,
            ShowCellToolTips = true
        };
        private readonly Button copyButton = new Button { Text = "Копировать", AutoSize = true, Enabled = false };
        private readonly Label selectionStatus = new Label { AutoSize = true, Anchor = AnchorStyles.Left };
        private bool updatingChecks;

        public ScopeBoxDialog(IReadOnlyList<LinkChoice> links, LinkChoice initialLink)
        {
            Text = CopyScopeBoxesCommand.Title;
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(1060, 535);
            MinimumSize = new Size(720, 340);
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;

            var selectAllButton = new Button { Text = "Выбрать все связи", AutoSize = true };
            var selectVisibleButton = new Button { Text = "Выбрать показанные", AutoSize = true };
            var clearButton = new Button { Text = "Снять весь выбор", AutoSize = true };
            var toolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
            toolbar.Controls.AddRange(new Control[] { linkFilter, selectAllButton, selectVisibleButton, clearButton });

            var cancelButton = new Button { Text = "Отмена", AutoSize = true, DialogResult = DialogResult.Cancel };
            var actionButtons = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.RightToLeft,
                AutoSize = true,
                WrapContents = false
            };
            actionButtons.Controls.AddRange(new Control[] { cancelButton, copyButton });

            var footer = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1 };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            footer.Controls.Add(selectionStatus, 0, 0);
            footer.Controls.Add(actionButtons, 1, 0);

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 1, RowCount = 3 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(toolbar, 0, 0);
            layout.Controls.Add(grid, 0, 1);
            layout.Controls.Add(footer, 0, 2);
            Controls.Add(layout);
            AcceptButton = copyButton;
            CancelButton = cancelButton;

            PopulateGrid(links);
            linkFilter.Items.Add("Все связи");
            linkFilter.Items.AddRange(links.ToArray());
            linkFilter.SelectedIndexChanged += (sender, args) => ApplyFilter();
            linkFilter.SelectedIndex = initialLink == null ? 0 : linkFilter.Items.IndexOf(initialLink);

            selectAllButton.Click += (sender, args) =>
            {
                linkFilter.SelectedIndex = 0;
                SetChecks(true, false);
            };
            selectVisibleButton.Click += (sender, args) => SetChecks(true, true);
            clearButton.Click += (sender, args) => SetChecks(false, false);
            grid.CurrentCellDirtyStateChanged += (sender, args) =>
            {
                if (grid.IsCurrentCellDirty && grid.CurrentCell?.ColumnIndex == CopyColumn)
                    grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            grid.CellValueChanged += (sender, args) =>
            {
                if (args.ColumnIndex == CopyColumn && !updatingChecks)
                    UpdateStatus();
            };
            copyButton.Click += ConfirmCopies;
        }

        public IReadOnlyList<ScopeBoxCopyRequest> SelectedRequests { get; private set; }

        private void PopulateGrid(IReadOnlyList<LinkChoice> links)
        {
            grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Копировать", Width = 88 });
            AddTextColumn("Связь Revit", 45, true);
            AddTextColumn("Исходная область", 25, true);
            AddTextColumn("Имя в проекте", 30, false);

            foreach (LinkChoice link in links)
            {
                string linkLabel = link.ToString();
                foreach (ScopeBoxChoice source in link.ScopeBoxes)
                {
                    string name = ScopeBoxNames.Suggest(source.Name, linkLabel, link.BuildingName);
                    int index = grid.Rows.Add(false, linkLabel, source.Name, name);
                    DataGridViewRow row = grid.Rows[index];
                    row.Tag = new ScopeBoxCopyRequest(link, source, name);
                    row.Cells[2].ToolTipText = source.ToString();
                }
            }
        }

        private void AddTextColumn(string title, float weight, bool readOnly)
        {
            grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = title,
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                FillWeight = weight,
                MinimumWidth = 115,
                ReadOnly = readOnly,
                SortMode = DataGridViewColumnSortMode.NotSortable
            });
        }

        private void ApplyFilter()
        {
            grid.EndEdit();
            grid.CurrentCell = null;
            var link = linkFilter.SelectedItem as LinkChoice;
            foreach (DataGridViewRow row in grid.Rows)
                row.Visible = link == null || ((ScopeBoxCopyRequest)row.Tag).Link == link;

            UpdateStatus();
        }

        private void SetChecks(bool check, bool visibleOnly)
        {
            grid.EndEdit();
            updatingChecks = true;
            try
            {
                foreach (DataGridViewRow row in grid.Rows)
                {
                    if (!visibleOnly || row.Visible)
                        row.Cells[CopyColumn].Value = check;
                }
            }
            finally
            {
                updatingChecks = false;
            }

            UpdateStatus();
        }

        private void UpdateStatus()
        {
            int count = grid.Rows.Cast<DataGridViewRow>().Count(IsChecked);
            selectionStatus.Text = $"Выбрано {count} из {grid.Rows.Count}";
            copyButton.Enabled = count > 0;
        }

        private void ConfirmCopies(object sender, System.EventArgs args)
        {
            if (!grid.EndEdit())
                return;

            var requests = new List<ScopeBoxCopyRequest>();
            foreach (DataGridViewRow row in grid.Rows.Cast<DataGridViewRow>().Where(IsChecked))
            {
                var entry = (ScopeBoxCopyRequest)row.Tag;
                string name = (row.Cells[NameColumn].Value as string)?.Trim();
                if (string.IsNullOrWhiteSpace(name) || !NamingUtils.IsValidName(name))
                {
                    if (!row.Visible)
                        linkFilter.SelectedItem = entry.Link;

                    grid.CurrentCell = row.Cells[NameColumn];
                    MessageBox.Show(this, $"Укажите допустимое имя для области «{entry.Source.Name}».",
                        Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    grid.BeginEdit(true);
                    return;
                }

                requests.Add(new ScopeBoxCopyRequest(entry.Link, entry.Source, name));
            }

            if (requests.Count > 0)
            {
                SelectedRequests = requests;
                DialogResult = DialogResult.OK;
            }
        }

        private static bool IsChecked(DataGridViewRow row) => row.Cells[CopyColumn].Value is true;
    }
}
