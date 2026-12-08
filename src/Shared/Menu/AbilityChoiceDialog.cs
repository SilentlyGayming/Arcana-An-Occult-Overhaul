using System;
using System.Collections.Generic;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.Hud;

namespace SupernaturalExpanded.Journal
{
    internal interface IAbilityChoice : IUIRewardTrait
    {
        string Body { get; }
        string Benefit { get; }
        UIImage Icon { get; }
    }

    internal interface IAbilityChoiceMetadata
    {
        string ColumnKey { get; }
        string Value { get; }
        uint Color { get; }
    }

    // A short colored piece of the detail area; a run that starts a line begins a new centered row.
    // Gap is the empty space, in layout units, left before the run on its row.
    internal struct ChoiceRun
    {
        internal readonly string Text;
        internal readonly uint Color;
        internal readonly bool NewLine;
        internal readonly float Gap;

        internal ChoiceRun(string text, uint color, bool newLine) : this(text, color, newLine, 0f)
        {
        }

        internal ChoiceRun(string text, uint color, bool newLine, float gap)
        {
            Text = text;
            Color = color;
            NewLine = newLine;
            Gap = gap;
        }
    }

    // Choices that describe themselves in colored runs instead of a single benefit line.
    // Reason is the short message explaining why a disabled choice cannot be accepted, or null.
    internal interface IAbilityChoiceDetails
    {
        List<ChoiceRun> Details { get; }
        string Reason { get; }
    }

    // A numeric value for the metadata column, so sorting by it is not alphabetical.
    internal interface IAbilityChoiceOrder
    {
        int Order { get; }
    }

    internal enum ChoiceFilter { Ready, Unlocked, All }

    internal delegate List<IAbilityChoice> ChoiceSource(ChoiceFilter filter);

    // Reuse the actual vanilla Lifetime Rewards shop chrome, table, icons and selection.
    // This dialog never creates the rewards shop controller or calls its purchase/model code.
    // With a ChoiceSource it becomes a filtered list: the native dropdown in the header, sortable columns,
    // dimmed unavailable rows and a compact detail strip above the buttons.
    internal sealed class AbilityChoiceDialog : ModalDialog
    {
        private readonly TableContainer table;
        private readonly Button accept;
        private readonly Text benefit;
        private readonly Layout benefitLayout;
        private readonly Layout extraColumnLayout;
        private IAbilityChoice result;
        private readonly string promptKey;
        private readonly ChoiceSource source;
        private readonly bool detailed;
        private readonly int columns;
        private readonly List<Layout> runLayouts = new List<Layout>();
        private readonly List<Text> runs = new List<Text>();
        private readonly Button[] sortButtons = new Button[3];
        private readonly WindowBase[] sortUp = new WindowBase[3];
        private readonly WindowBase[] sortDown = new WindowBase[3];
        private Layout sortLayout, listBackgroundLayout;
        private WindowBase sortRoot;
        private ComboBox filter;
        private List<IAbilityChoice> shown;
        private ChoiceFilter filterMode;
        private int sortColumn;
        private bool descending;

        private const int MostRuns = 64;
        private const float Left = 24f, Right = 756f, TableTop = 86f, HeaderHeight = 28f, RowHeight = 76f;
        private const uint FilteredRows = 5u;
        private const float DetailTop = 500f, DetailBottom = 616f, RunHeight = 30f, RunSpacing = 34f;
        private const float DetailLeft = 30f, DetailRight = 750f;
        private const uint DimShade = 0x73FFFFFF, DimText = 0xFF7D8696;
        private static readonly float[] ColumnWidths = { 230f, 100f, 380f };

        private AbilityChoiceDialog(List<IAbilityChoice> choices, string titleKey, string columnKey, string acceptKey, string promptKey)
            : this(choices, choices[0], null, ChoiceFilter.Ready, titleKey, columnKey, acceptKey, promptKey, null)
        {
        }

        private AbilityChoiceDialog(List<IAbilityChoice> choices, IAbilityChoice template, ChoiceSource source, ChoiceFilter filterMode,
            string titleKey, string columnKey, string acceptKey, string promptKey, string emptyKey)
            : base("HUDRewardTraitsShopDialog", 1, true, PauseMode.PauseSimulator, null)
        {
            this.promptKey = promptKey;
            this.source = source;
            this.filterMode = filterMode;
            shown = choices;
            detailed = source != null && template is IAbilityChoiceDetails;
            if (mModalDialogWindow == null) throw new InvalidOperationException("Lifetime Rewards layout is unavailable.");
            table = mModalDialogWindow.GetChildByID(0x03e4e810, true) as TableContainer;
            accept = mModalDialogWindow.GetChildByID(0x03e4e822, true) as Button;
            Text nativeBenefit = mModalDialogWindow.GetChildByID(0x03e4e825, true) as Text;
            Button close = mModalDialogWindow.GetChildByID(0x03e4e800, true) as Button;
            if (table == null || accept == null || nativeBenefit == null || close == null)
                throw new InvalidOperationException("Lifetime Rewards controls are unavailable.");
            // Keep the native Lifetime Rewards chrome, but give every control a
            // deterministic area in the dialog's own coordinate system.
            mModalDialogWindow.Area = new Rect(0f, 0f, 780f, detailed ? 680f : 610f);
            Text title = FindTitle(mModalDialogWindow, nativeBenefit);
            if (title != null)
            {
                Reparent(title, mModalDialogWindow);
                title.Caption = JournalText.Get(titleKey);
                title.Area = new Rect(24f, 18f, 756f, 48f);
            }
            Reparent(table, mModalDialogWindow);
            table.Area = new Rect(24f, 68f, 756f, 478f);
            table.RowHeight = 76;
            table.VisibleRows = 5;
            // The filtered list runs from the header down to the detail strip; its grid keeps painting
            // rows below the last entry so a short list still fills the panel.
            if (detailed) table.Area = new Rect(Left, TableTop, Right, TableTop + HeaderHeight + RowHeight * FilteredRows);
            table.SelectableRows = true;
            table.NumSelectableRows = 1;
            table.Sortable = false;
            table.GridLinesVisible = false;
            table.ColumnDividerSpace = false;
            // The donor's background image retains the original shop width.
            // Let the actual grid paint complete rows instead of that image.
            table.BGVisible = false;
            table.Gutter = new Rect(0f, 0f, 0f, 0f);
            table.AlternateRowColor = new Color(0xFFD8E9F3u);
            Grid grid = table.InternalGrid;
            grid.SetBackgroundColor(0xFFE2F3F9u);
            grid.ColumnGrid = false;
            grid.RowGrid = false;
            grid.DrawOutline = false;
            grid.DrawGridOutline = false;
            grid.DrawPastLastRow = detailed;
            grid.DrawPastLastColumn = false;
            grid.ScaleCellContents = false;
            grid.CellGutter = new Rect(0f, 0f, 0f, 0f);
            IAbilityChoiceMetadata metadata = template as IAbilityChoiceMetadata;
            if (metadata != null) extraColumnLayout = BorrowColumn(table);
            columns = metadata == null ? 2 : 3;
            int columnIndex = 0;
            float left = 0f;
            for (uint i = 0; i < 64; i++)
            {
                WindowBase child = table.GetChildByIndex(i);
                if (child == null) break;
                ColumnControl column = child as ColumnControl;
                if (column == null) continue;
                bool first = columnIndex == 0;
                bool extra = metadata != null && columnIndex == 1;
                float width = metadata == null ? (first ? 260f : 450f) : ColumnWidths[Math.Min(columnIndex, 2)];
                column.Area = new Rect(left, 0f, left + width, 28f);
                column.HeaderCaptionId = first ? columnKey : extra ? metadata.ColumnKey : "Arcana.Fairy.Absorb.DescriptionColumn";
                column.HeaderTooltipTextId = column.HeaderCaptionId;
                column.Sortable = false;
                column.LayoutName = metadata == null ? (first ? NativeLayouts.AbsorbNameCell : NativeLayouts.AbsorbDescriptionCell)
                    : first ? NativeLayouts.ChoiceShortNameCell : extra ? NativeLayouts.ChoiceMetadataCell : NativeLayouts.ChoiceShortDescriptionCell;
                left += width; columnIndex++;
            }
            if (columnIndex != columns) throw new InvalidOperationException("The choice table has an unexpected column count.");
            accept.Caption = JournalText.Get(acceptKey);
            accept.TooltipText = accept.Caption;
            accept.Enabled = false;
            accept.Click += OnAccept;
            close.Click += OnCancel;
            Reparent(accept, mModalDialogWindow);
            Reparent(close, mModalDialogWindow);
            accept.Area = detailed ? new Rect(204f, 628f, 374f, 658f) : new Rect(204f, 556f, 374f, 586f);
            close.Area = detailed ? new Rect(406f, 628f, 576f, 658f) : new Rect(406f, 556f, 576f, 586f);
            OkayID = accept.ID;
            CancelID = close.ID;
            // The native funds label has its own anchored geometry. Use a clean,
            // wrapped text control rather than carrying those offsets forward.
            nativeBenefit.Visible = false;
            benefitLayout = UIManager.LoadLayoutAndAddToWindow(NativeLayouts.Key(NativeLayouts.AbsorbBenefit), UICategory.Dialogs);
            benefit = NativeLayouts.Root<Text>(benefitLayout, NativeLayouts.AbsorbBenefit);
            Reparent(benefit, mModalDialogWindow);
            benefit.Caption = Prompt(promptKey);
            if (detailed) benefit.Area = new Rect(DetailLeft, DetailTop, DetailRight, DetailBottom);
            HideDonorControls(mModalDialogWindow, title, benefit, close);
            if (detailed)
            {
                listBackgroundLayout = UIManager.LoadLayoutAndAddToWindow(NativeLayouts.Key(NativeLayouts.ChoiceListBackground), UICategory.Dialogs);
                WindowBase background = NativeLayouts.Root<WindowBase>(listBackgroundLayout, NativeLayouts.ChoiceListBackground);
                Reparent(background, table);
                background.Area = new Rect(0f, HeaderHeight, 710f, HeaderHeight + RowHeight * FilteredRows);
                background.IgnoreMouse = true;
                background.MoveToBack();
                BuildRuns();
                BuildFilter();
                if (metadata != null) BuildSortHeader();
                sortColumn = metadata != null ? 1 : 0;
                shown = Ordered(choices);
            }
            Populate(table, shown);
            if (detailed) { table.Flush(); FitTable(); Dim(); }
            table.SelectedItem = -1;
            table.SelectionChanged += OnSelection;
            ShowDetails(null);
            ShowSortState();
            Rect area = mModalDialogWindow.Area;
            Rect parent = mModalDialogWindow.Parent.Area;
            float x = (parent.Width - area.Width) / 2f;
            float y = (parent.Height - area.Height) / 2f;
            mModalDialogWindow.Area = new Rect(x, y, x + area.Width, y + area.Height);
            if (table.NumberRows != shown.Count) throw new InvalidOperationException("The moodlet table lost rows during population.");
        }
        private static void Populate(TableContainer table, List<IAbilityChoice> choices)
        {
            // Flush initializes columns and may CLEAR rows. It must precede population.
            table.Clear();
            table.Flush();
            foreach (IAbilityChoice choice in choices)
            {
                TableRow row = table.CreateRow();
                row.RowController = new RewardTraitStoreInventoryRowController(row, table, choice);
                FixedMoodletName name = new FixedMoodletName(row.CellWindows[0]);
                name.Entry = choice.Name;
                name.IconImage = choice.Icon;
                row.CellControllers[0] = name;
                IAbilityChoiceMetadata metadata = choice as IAbilityChoiceMetadata;
                int descriptionIndex = metadata == null ? 1 : 2;
                if (metadata != null)
                {
                    FixedMoodletDescription value = new FixedMoodletDescription(row.CellWindows[1]);
                    value.Entry = metadata.Value;
                    value.Color = new Color(metadata.Color);
                    row.CellControllers[1] = value;
                }
                FixedMoodletDescription description = new FixedMoodletDescription(row.CellWindows[descriptionIndex]);
                description.Entry = choice.Body;
                if (row.CellControllers.Count == descriptionIndex) row.CellControllers.Add(description);
                else row.CellControllers[descriptionIndex] = description;
                table.AddRow(row);
            }
        }
        private static string Prompt(string key) { return String.IsNullOrEmpty(key) ? String.Empty : JournalText.Get(key); }

        private void BuildRuns()
        {
            for (int i = 0; i < MostRuns; i++)
            {
                Layout layout = UIManager.LoadLayoutAndAddToWindow(NativeLayouts.Key(NativeLayouts.ChoiceDetailRun), UICategory.Dialogs);
                runLayouts.Add(layout);
                Text run = NativeLayouts.Root<Text>(layout, NativeLayouts.ChoiceDetailRun);
                Reparent(run, mModalDialogWindow);
                run.IgnoreMouse = true;
                run.Visible = false;
                runs.Add(run);
            }
        }

        // Use the actual Lifetime Rewards dropdown from this modal's donor layout.
        // Its drawable, popup and input behavior continue to follow the installed UI skin.
        private void BuildFilter()
        {
            filter = mModalDialogWindow.GetChildByID(0x03e4e827, true) as ComboBox;
            if (filter == null) throw new InvalidOperationException("Lifetime Rewards filter is unavailable.");
            Reparent(filter, mModalDialogWindow);
            filter.Area = new Rect(486f, 50f, Right - 22f, 76f);
            filter.ValueList.Clear();
            filter.ValueList.Add(JournalText.Get("Arcana.Enchant.Filter.Ready"), ChoiceFilter.Ready);
            filter.ValueList.Add(JournalText.Get("Arcana.Enchant.Filter.Unlocked"), ChoiceFilter.Unlocked);
            filter.ValueList.Add(JournalText.Get("Arcana.Enchant.Filter.All"), ChoiceFilter.All);
            filter.VisibleValuesCount = 3;
            filter.CurrentSelection = (uint)filterMode;
            filter.TooltipText = JournalText.Get("Arcana.Enchant.Filter.Tooltip");
            filter.Visible = true;
            filter.SelectionChange += OnFilter;
        }

        private void OnFilter(WindowBase sender, UISelectionChangeEventArgs args)
        {
            uint selection = filter.CurrentSelection;
            if (selection > (uint)ChoiceFilter.All) return;
            filterMode = (ChoiceFilter)selection;
            Refill(source(filterMode));
        }

        // EA's UpdateGridSize shrinks the viewport to min(row count, visible rows).
        // Restore a five-row viewport after native row population, including an empty list.
        // No dummy recipes or per-frame resize polling are needed.
        private void FitTable()
        {
            table.Area = new Rect(Left, TableTop, Right, TableTop + HeaderHeight + RowHeight * FilteredRows);
            table.InternalGrid.Area = new Rect(0f, HeaderHeight, 710f, HeaderHeight + RowHeight * FilteredRows);
            table.InternalGrid.Visible = true;
            table.InternalGrid.DrawPastLastRow = true;
            Rect scroll = table.VScrollBar.Area;
            table.VScrollBar.Area = new Rect(scroll.TopLeft.x, HeaderHeight, scroll.BottomRight.x, HeaderHeight + RowHeight * FilteredRows);
        }

        // Clickable headers laid exactly over the native column headers.
        private void BuildSortHeader()
        {
            sortLayout = UIManager.LoadLayoutAndAddToWindow(NativeLayouts.Key(NativeLayouts.ChoiceSortHeader), UICategory.Dialogs);
            WindowBase root = NativeLayouts.Root<WindowBase>(sortLayout, NativeLayouts.ChoiceSortHeader);
            Reparent(root, mModalDialogWindow);
            sortRoot = root;
            root.Area = new Rect(Left, TableTop, Left + ColumnWidths[0] + ColumnWidths[1] + ColumnWidths[2], TableTop + HeaderHeight);
            root.Visible = true;
            root.IgnoreMouse = true; // decorative arrows only; buttons are direct dialog children
            float left = 0f;
            for (int i = 0; i < 3; i++)
            {
                int column = i;
                Rect cell = new Rect(left, 0f, left + ColumnWidths[i], HeaderHeight);
                sortButtons[i] = NativeLayouts.Require<Button>(root, NativeLayouts.ChoiceFirstSortButton + (uint)i);
                sortUp[i] = NativeLayouts.Require<WindowBase>(root, NativeLayouts.ChoiceFirstSortArrow + (uint)i);
                sortDown[i] = NativeLayouts.Require<WindowBase>(root, NativeLayouts.ChoiceFirstSortArrowDown + (uint)i);
                // A native button under a mouse-transparent layout root may never receive input.
                // Place the actual hit controls directly in the modal's coordinate system.
                sortButtons[i].DisposeOnDetach = false;
                Reparent(sortButtons[i], mModalDialogWindow);
                sortButtons[i].Area = new Rect(Left + cell.TopLeft.x, TableTop, Left + cell.BottomRight.x, TableTop + HeaderHeight);
                sortButtons[i].Caption = String.Empty;
                sortButtons[i].ButtonType = Button.ButtonTypes.Standard;
                sortButtons[i].IgnoreMouse = false;
                sortButtons[i].Enabled = true;
                sortButtons[i].Visible = true;
                sortUp[i].Area = sortDown[i].Area = new Rect(left, 0f, left + ColumnWidths[i] - 6f, HeaderHeight);
                sortUp[i].IgnoreMouse = sortDown[i].IgnoreMouse = true;
                sortButtons[i].Click += delegate(WindowBase sender, UIButtonClickEventArgs args) { SortBy(column); args.Handled = true; };
                left += ColumnWidths[i];
            }
        }

        private void SortBy(int column)
        {
            descending = column == sortColumn && !descending;
            sortColumn = column;
            ShowSortState();
            Refill(shown);
        }

        private void ShowSortState()
        {
            if (sortRoot != null) sortRoot.MoveToFront();
            for (int i = 0; i < 3; i++)
            {
                if (sortUp[i] == null) continue;
                sortButtons[i].MoveToFront();
                sortUp[i].Visible = i == sortColumn && !descending;
                sortDown[i].Visible = i == sortColumn && descending;
            }
        }

        private List<IAbilityChoice> Ordered(List<IAbilityChoice> choices)
        {
            List<IAbilityChoice> sorted = choices == null ? new List<IAbilityChoice>() : new List<IAbilityChoice>(choices);
            sorted.Sort(Compare);
            return sorted;
        }

        // Tiers sort by number, then everything falls back to the name so equal rows keep a stable order.
        private int Compare(IAbilityChoice a, IAbilityChoice b)
        {
            int order = 0;
            if (sortColumn == 1)
            {
                IAbilityChoiceOrder first = a as IAbilityChoiceOrder, second = b as IAbilityChoiceOrder;
                if (first != null && second != null) order = first.Order.CompareTo(second.Order);
            }
            else if (sortColumn == 2) order = String.Compare(a.Body, b.Body, StringComparison.CurrentCulture);
            if (order == 0) order = String.Compare(a.Name, b.Name, StringComparison.CurrentCulture);
            return descending ? -order : order;
        }

        // Rebuilds the rows in the current order, keeping the selected choice selected when it is still listed.
        private void Refill(List<IAbilityChoice> choices)
        {
            IAbilityChoice previous = Selected();
            shown = Ordered(choices);
            table.SelectedItem = -1;
            Populate(table, shown);
            table.Flush();
            FitTable();
            Dim();
            int index = -1;
            for (int i = 0; i < shown.Count && previous != null; i++)
                if (Object.ReferenceEquals(shown[i], previous)) { index = i; break; }
            table.SelectedItem = index;
            ShowDetails(index < 0 ? null : shown[index]);
            ShowSortState(); // native Flush can restack table controls
        }

        // Unavailable rows stay selectable so their requirements can be read, but they are faded like disabled native rows.
        private void Dim()
        {
            for (int i = 0; i < table.NumberRows; i++)
            {
                TableRow row = table.GetRow(i);
                RewardTraitStoreInventoryRowController controller = row == null ? null : row.RowController as RewardTraitStoreInventoryRowController;
                IAbilityChoice choice = controller == null ? null : controller.ShopItem as IAbilityChoice;
                if (choice == null) continue;
                controller.Disabled = choice.IsTraitDisabled();
                if (!choice.IsTraitDisabled()) continue;
                for (int cell = 0; cell < columns; cell++)
                {
                    row.CellWindows[cell].ShadeColor = new Color(DimShade);
                    IAbilityChoiceDetails details = choice as IAbilityChoiceDetails;
                    row.CellWindows[cell].TooltipText = details == null ? String.Empty : details.Reason;
                    DimLabels(row.CellWindows[cell]);
                    FixedMoodletDescription text = row.CellControllers[cell] as FixedMoodletDescription;
                    if (text != null) text.Color = new Color(DimText);
                }
            }
        }

        private static void DimLabels(WindowBase window)
        {
            Text text = window as Text;
            if (text != null) text.TextColor = new Color(DimText);
            for (uint i = 0; i < 64; i++)
            {
                WindowBase child = window.GetChildByIndex(i);
                if (child == null) break;
                DimLabels(child);
            }
        }

        private void ShowDetails(IAbilityChoice selected)
        {
            accept.Enabled = selected != null && !selected.IsTraitDisabled();
            if (!detailed)
            {
                benefit.Caption = selected == null ? Prompt(promptKey) : selected.Benefit;
                return;
            }
            IAbilityChoiceDetails details = selected as IAbilityChoiceDetails;
            string reason = details == null ? null : details.Reason;
            accept.TooltipText = accept.Enabled || String.IsNullOrEmpty(reason) ? accept.Caption : reason;
            benefit.Visible = false;
            benefit.Caption = String.Empty;
            PaintRuns(details);
        }

        // Lays the runs out in centered rows, wrapping a run onto the next row when it no longer fits.
        private void PaintRuns(IAbilityChoiceDetails details)
        {
            List<ChoiceRun> items = details == null ? new List<ChoiceRun>() : details.Details;
            List<List<Text>> rows = new List<List<Text>>();
            List<float> widths = new List<float>();
            Dictionary<Text, float> gaps = new Dictionary<Text, float>();
            float width = DetailRight - DetailLeft;
            int used = 0;
            foreach (ChoiceRun item in items)
            {
                if (used >= runs.Count) break;
                Text run = runs[used++];
                run.Caption = item.Text;
                run.TextColor = new Color(item.Color);
                run.Area = new Rect(0f, 0f, width, RunHeight);
                run.AutoSize(false);
                float runWidth = Math.Min(width, run.Area.Width);
                float gap = Math.Max(0f, item.Gap);
                if (rows.Count == 0 || item.NewLine || widths[widths.Count - 1] + gap + runWidth > width)
                {
                    rows.Add(new List<Text>());
                    widths.Add(0f);
                    gap = 0f;
                }
                gaps[run] = gap;
                rows[rows.Count - 1].Add(run);
                widths[widths.Count - 1] += gap + runWidth;
            }
            float top = DetailTop + Math.Max(0f, (DetailBottom - DetailTop - rows.Count * RunSpacing) / 2f);
            for (int row = 0; row < rows.Count; row++)
            {
                float x = DetailLeft + (width - widths[row]) / 2f;
                float y = top + row * RunSpacing;
                foreach (Text run in rows[row])
                {
                    x += gaps[run];
                    float runWidth = Math.Min(width, run.Area.Width);
                    run.Area = new Rect(x, y, x + runWidth, y + RunHeight);
                    run.Visible = y + RunHeight <= DetailBottom + 2f;
                    x += runWidth;
                }
            }
            for (int i = used; i < runs.Count; i++) runs[i].Visible = false;
        }

        private static Layout BorrowColumn(TableContainer destination)
        {
            // Reuse a real, already initialized native ColumnControl. Its header
            // visuals follow the user's UI skin; no custom control IDs or manual
            // managed-control registration are needed.
            Layout layout = UIManager.LoadLayoutAndAddToWindow(ResourceKey.CreateUILayoutKey("HUDRewardTraitsShopDialog", 0), UICategory.Dialogs);
            try
            {
                WindowBase donor = layout.GetWindowByExportID(1);
                if (donor == null) throw new InvalidOperationException("The column donor is unavailable.");
                donor.Visible = false;
                TableContainer source = donor.GetChildByID(0x03e4e810, true) as TableContainer;
                if (source == null) throw new InvalidOperationException("The column donor table is unavailable.");
                for (uint i = 0; i < 64; i++)
                {
                    WindowBase child = source.GetChildByIndex(i);
                    if (child == null) break;
                    ColumnControl column = child as ColumnControl;
                    if (column == null) continue;
                    column.ID = 0x53E00A05;
                    column.DisposeOnDetach = false;
                    source.RemoveChild(column);
                    destination.AddColumn(column);
                    column.Visible = true;
                    return layout;
                }
                throw new InvalidOperationException("The donor has no native column.");
            }
            catch { layout.Dispose(); throw; }
        }

        // Descriptions wrap INSIDE their cell. AutoSize must not grow a cell
        // beyond the shared grid row/column bounds after population.
        private sealed class FixedMoodletName : TableIconAndTextController
        {
            internal FixedMoodletName(WindowBase window) : base(window) { }
            public override float ForceAutosize(float height) { return 0f; }
        }
        private sealed class FixedMoodletDescription : TableTextController
        {
            internal FixedMoodletDescription(WindowBase window) : base(window) { }
            public override float ForceAutosize(float height) { return 0f; }
        }
        // Every control this dialog uses now sits directly on the dialog. The rest of the
        // donor (description panel, funds row, separators) keeps its original shop geometry,
        // so hide it all instead of chasing individual IDs. Full-size backgrounds stay.
        private void HideDonorControls(WindowBase dialog, Text title, Text summary, Button close)
        {
            Rect bounds = dialog.Area;
            List<WindowBase> donor = new List<WindowBase>();
            for (uint i = 0; i < 1024; i++)
            {
                WindowBase child = dialog.GetChildByIndex(i);
                if (child == null) break;
                if (child == table || child == accept || child == close || child == title || child == summary ) continue;
                Rect area = child.Area;
                if (area.Width >= bounds.Width * 0.9f && area.Height >= bounds.Height * 0.9f) continue;
                donor.Add(child);
            }
            foreach (WindowBase child in donor) child.Visible = false;
        }
        private static void Reparent(WindowBase child, WindowBase parent)
        {
            if (child == null || child.Parent == parent) return;
            if (child.Parent != null) child.Parent.RemoveChild(child);
            parent.AddChild(child);
        }
        // The donor title is static layout text with no control ID in EA's code, so it is
        // found by position: the topmost captioned Text outside the table, funds line, filter and buttons.
        // Matching its caption would only work in English.
        private Text FindTitle(WindowBase dialog, WindowBase funds)
        {
            Text best = null;
            float top = float.MaxValue;
            Search(dialog, funds, ref best, ref top);
            return best;
        }
        private void Search(WindowBase window, WindowBase funds, ref Text best, ref float top)
        {
            if (window == null || window == table || window == funds || window is ComboBox || window is Button) return;
            Text text = window as Text;
            if (text != null && !string.IsNullOrEmpty(text.Caption))
            {
                float y = text.WindowToScreen(new Vector2(0f, 0f)).y;
                if (y < top) { top = y; best = text; }
            }
            for (uint i = 0; i < 1024; i++)
            {
                WindowBase child = window.GetChildByIndex(i);
                if (child == null) break;
                Search(child, funds, ref best, ref top);
            }
        }
        private IAbilityChoice Selected()
        {
            if (table.SelectedItem < 0 || table.SelectedItem >= table.NumberRows) return null;
            TableRow row = table.GetRow(table.SelectedItem);
            RewardTraitStoreInventoryRowController controller = row == null ? null : row.RowController as RewardTraitStoreInventoryRowController;
            return controller == null ? null : controller.ShopItem as IAbilityChoice;
        }
        private void OnSelection(WindowBase sender, UISelectionChangeEventArgs args)
        {
            ShowDetails(Selected());
        }
        private void OnAccept(WindowBase sender, UIButtonClickEventArgs args)
        {
            result = Selected();
            if (result != null && result.IsTraitDisabled()) result = null;
            if (result != null) EndDialog(0);
            args.Handled = true;
        }
        private void OnCancel(WindowBase sender, UIButtonClickEventArgs args)
        { result = null; EndDialog(0); args.Handled = true; }
        internal static IAbilityChoice Show(List<IAbilityChoice> choices, string titleKey, string columnKey, string acceptKey, string promptKey)
        {
            if (!EnableModalDialogs || choices == null || choices.Count == 0) return null;
            choices.Sort(delegate(IAbilityChoice a, IAbilityChoice b) { return String.Compare(a.Name, b.Name, StringComparison.CurrentCulture); });
            using (AbilityChoiceDialog dialog = new AbilityChoiceDialog(choices, titleKey, columnKey, acceptKey, promptKey))
                return Run(dialog);
        }

        // A filtered list: the source is asked again whenever the native dropdown changes.
        // The full list decides the table's columns, so the full list must not be empty; the shown list may be.
        internal static IAbilityChoice Show(ChoiceSource source, ChoiceFilter filterMode, string titleKey, string columnKey,
            string acceptKey, string promptKey, string emptyKey)
        {
            if (!EnableModalDialogs || source == null) return null;
            List<IAbilityChoice> all = source(ChoiceFilter.All);
            if (all == null || all.Count == 0) return null;
            List<IAbilityChoice> shown = source(filterMode) ?? new List<IAbilityChoice>();
            using (AbilityChoiceDialog dialog = new AbilityChoiceDialog(shown, all[0], source, filterMode, titleKey, columnKey,
                acceptKey, promptKey, emptyKey))
                return Run(dialog);
        }

        private static IAbilityChoice Run(AbilityChoiceDialog dialog)
        {
            try { dialog.StartModal(); return dialog.result; }
            finally
            {
                try
                {
                    foreach (Layout layout in dialog.runLayouts) layout.Dispose();
                    if (dialog.listBackgroundLayout != null) dialog.listBackgroundLayout.Dispose();
                    if (dialog.sortLayout != null) dialog.sortLayout.Dispose();
                    if (dialog.extraColumnLayout != null) dialog.extraColumnLayout.Dispose();
                }
                finally { if (dialog.benefitLayout != null) dialog.benefitLayout.Dispose(); }
            }
        }
    }
}
