namespace Arcana
{
    using global::System;
    using global::System.Collections.Generic;
    using global::System.Reflection;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.Gameplay.Interactions;
    using global::Sims3.SimIFace;
    using global::Sims3.UI;
    using global::Sims3.UI.Hud;

    public static class TinyUIFixForTS3Integration
    {
        public delegate float ScaleProvider();
        public static ScaleProvider getUIScale = delegate { return 1f; };
    }

    internal static class NativeLayouts
    {
        internal const string Settings = "SupernaturalExpandedArcanaSettings_r5";
        internal const uint SettingsFirstTab = 0x53E01010;
        internal const uint SettingsHeader = 0x53E01020;
        internal const uint SettingsReset = 0x53E01021;
        internal const uint SettingsFirstRow = 0x53E01040;
        internal const uint SettingsRowStride = 16;
        internal const string Journal = "SupernaturalExpandedJournalDialog_r97";
        internal const string FairyNeedsCover = "SupernaturalExpandedFairyNeedsCover_r1";
        internal const uint FairyNeedsDust = 0x53E00B02;
        internal const string HudButton = "SupernaturalExpandedJournalHudButton_r16";
        internal const string PerkTooltip = "SupernaturalExpandedPerkTooltip_r4";
        internal const string AbsorbNameCell = "SupernaturalExpandedAbsorbNameCell_r1";
        internal const string AbsorbDescriptionCell = "SupernaturalExpandedAbsorbDescriptionCell_r3";
        internal const string ChoiceShortNameCell = "SupernaturalExpandedChoiceShortNameCell_r1";
        internal const string ChoiceMetadataCell = "SupernaturalExpandedChoiceMetadataCell_r1";
        internal const string ChoiceShortDescriptionCell = "SupernaturalExpandedChoiceShortDescriptionCell_r1";
        internal const string AbsorbBenefit = "SupernaturalExpandedAbsorbBenefit_r1";
        internal const string ChoiceDetailRun = "SupernaturalExpandedChoiceDetailRun_r3";
        internal const string EnchantmentTooltipFooter = "SupernaturalExpandedEnchantmentTooltipFooter_r1";
        internal const string ChoiceListBackground = "SupernaturalExpandedChoiceListBackground_r1";
        internal const string ChoiceSortHeader = "SupernaturalExpandedChoiceSortHeader_r1";
        internal const uint ChoiceFirstSortButton = 0x53E00A11;
        internal const uint ChoiceFirstSortArrow = 0x53E00A14;
        internal const uint ChoiceFirstSortArrowDown = 0x53E00A18;
        internal const string PurchaseFlight = "SupernaturalExpandedPurchaseFlight_r1";
        internal const int RootExport = 1;

        internal const uint MagicBar = 0x0DFC29C0;
        internal const uint SimName = 0xEF984401;
        internal const uint SimologyTraits = 0xEF98440A;
        internal const uint FamilyTree = 0xEF984410;
        internal const uint Celebrity = 0xEF984412;
        internal const uint Zodiac = 0xEF984420;
        internal const uint CollectionOkay = 0x05EF6BD1;

        internal const uint Title = 0x53E00003;
        internal const uint Portrait = 0x53E00004;
        internal const uint PortraitFrame = 0x53E00005;
        internal const uint JournalSimName = 0x53E00006;
        internal const uint OccultRank = 0x53E0000C;
        internal const uint Close = 0x53E00009;
        internal const uint Content = 0x53E0000A;
        internal const uint Cancel = 0x53E0000D;
        internal const uint FrameUpper = 0x53E00020;
        internal const uint FrameLowerLeft = 0x53E00022;
        internal const uint FrameFooter = 0x53E00024;
        internal const uint HudGlyph = 0x53E0000B;
        internal const uint PerkPulse = 0x53E000ED;
        internal const uint FirstTab = 0x53E00010;

        internal const uint GrimoireFirstTab = 0x53E00180;
        internal const uint GrimoireFirstIcon = 0x53E00188;
        internal const uint GrimoireFirstCaption = 0x53E00190;
        internal const uint GrimoireListPanel = 0x53E000D0;
        internal const uint GrimoireListBody = 0x53E000D1;
        internal const uint GrimoireListTitle = 0x53E000D2;
        internal const uint GrimoireEmptyList = 0x53E000D4;
        internal const uint GrimoireTierHeader = 0x53E000D7;
        internal const uint GrimoireCostHeader = 0x53E000D8;
        internal const uint GrimoireFirstColumnButton = 0x53E000D9;
        internal const uint GrimoireTableHeader = 0x53E000DC;
        internal const uint GrimoireFirstSortArrow = 0x53E000DF;
        internal const uint GrimoireFirstSortDescending = 0x53E000E2;
        internal const uint GrimoireDescriptionPanel = 0x53E000E5;
        internal const uint GrimoireDescriptionBody = 0x53E000E6;
        internal const uint GrimoireDescriptionName = 0x53E000E7;
        internal const uint GrimoireDescriptionText = 0x53E000E8;
        internal const uint GrimoireDescriptionPrompt = 0x53E000F0;
        internal const uint GrimoireDescriptionMeta = 0x53E000F1;
        internal const uint GrimoireDescriptionCost = 0x53E000F2;
        internal const uint GrimoireTypeHeader = 0x53E001A0;
        internal const uint GrimoireTypeButton = 0x53E001A1;
        internal const uint GrimoireTypeSortArrow = 0x53E001A2;
        internal const uint GrimoireTypeSortDescending = 0x53E001A3;
        internal const uint GrimoireFirstRowType = 0x53E001B0;
        internal const uint GrimoireIngredientsHeader = 0x53E001C0;
        internal const uint GrimoireIngredientsButton = 0x53E001C1;
        internal const uint GrimoireIngredientsSortArrow = 0x53E001C2;
        internal const uint GrimoireIngredientsSortDescending = 0x53E001C3;
        internal const uint GrimoireDescriptionIngredients = 0x53E001C4;
        internal const uint GrimoireDescriptionDuration = 0x53E001C5;
        internal const uint GrimoireDescriptionTierValue = 0x53E001C6;
        internal const uint GrimoireDescriptionCostValue = 0x53E001C7;
        internal const uint GrimoireDescriptionDurationValue = 0x53E001C8;
        internal const uint GrimoireFirstInspectorIngredient = 0x53E001D0;
        internal const uint GrimoireFirstRowIngredient = 0x53E00600;
        internal const uint GrimoireFirstRow = 0x53E00100;
        internal const uint GrimoireScrollTrack = 0x53E00150;
        internal const uint GrimoireScrollThumb = 0x53E00151;
        internal const uint GrimoireScrollUp = 0x53E00152;
        internal const uint GrimoireScrollDown = 0x53E00153;
        internal const uint OverviewFrame = 0x53E00300;
        internal const uint OverviewHeaderCell = 0x53E0030A;
        internal const uint OverviewHeaderTitle = 0x53E0030D;
        internal const uint OverviewRankTitle = 0x53E0031C;
        internal const uint OverviewRankText = 0x53E0031D;
        internal const uint OverviewArtwork = 0x53E00320;
        internal const uint OverviewLifeIcon = 0x53E00321;
        internal const uint OverviewLifeTitle = 0x53E00322;
        internal const uint OverviewLifeText = 0x53E00323;
        internal const uint OverviewRankNumeral = 0x53E00325;
        internal const uint OverviewLifeArt = 0x53E0032E;
        internal const uint OverviewFirstList = 0x53E00340;
        internal const uint OverviewListStride = 0x40;
        internal const uint OverviewScrollOffset = 0x30;
        internal const uint StatusPanel = 0x53E00090;
        internal const uint StatusProgress = 0x53E000A0;
        internal const uint StatusPower = 0x53E000B0;
        internal const uint StatusSparkleFirst = 0x53E00260;

        internal static ResourceKey Key(string name)
        {
            return ResourceKey.CreateUILayoutKey(name, 0);
        }

        internal static T Root<T>(Layout layout, string name) where T : WindowBase
        {
            T control = !NativeUi.HasLayout(layout)
                ? null : layout.GetWindowByExportID(RootExport) as T;
            if (control == null)
            {
                throw new InvalidOperationException("Could not load the journal layout " + name + ".");
            }
            return control;
        }

        internal static T Find<T>(WindowBase root, uint id) where T : WindowBase
        {
            return root.GetChildByID(id, true) as T;
        }

        internal static T Require<T>(WindowBase root, uint id) where T : WindowBase
        {
            T control = Find<T>(root, id);
            if (control == null)
            {
                throw new InvalidOperationException("Expected " + typeof(T).Name + " at control " + id.ToString("X8") + ".");
            }
            return control;
        }

        internal static Rect Box(float x, float y, float width, float height)
        {
            return new Rect(x, y, x + width, y + height);
        }

        internal static float UIScale()
        {
            float scale = TinyUIFixForTS3Integration.getUIScale();
            return scale > 0 && scale <= 4f ? scale : 1f;
        }

        internal static void Release(Layout layout, bool windowsGone)
        {
            if (layout == null)
            {
                return;
            }

            try
            {
                if (!windowsGone && NativeUi.HasLayout(layout))
                {
                    layout.Shutdown();
                }
            }
            finally
            {
                layout.Dispose();
            }
        }
    }

    internal static class NativeUi
    {
        private static readonly MethodInfo HudInstance = NativeReflection.Getter(typeof(HudController), "Instance", NativeReflection.Static);
        private static readonly MethodInfo SimDisplayInstance = NativeReflection.Getter(typeof(SimDisplay), "Instance", NativeReflection.Static);
        private static readonly Type SimologyPanelType = typeof(HudController).Assembly.GetType("Sims3.UI.Hud.SimologyPanel");
        private static readonly MethodInfo SimologyInstance = NativeReflection.Getter(SimologyPanelType, "Instance", NativeReflection.Static);
        private static readonly EventInfo HudStateChanged = typeof(HudController).GetEvent("InfoStateChange", NativeReflection.Instance);
        private static readonly EventInfo WindowShutdown = typeof(WindowBase).GetEvent("InternalWindowShutdown", NativeReflection.Instance);
        private static readonly MethodInfo LayoutHandle = NativeReflection.Getter(typeof(Layout), "LayoutHandle", NativeReflection.Instance);
        private static readonly MethodInfo WindowHandle = NativeReflection.Getter(typeof(WindowBase), "WinHandle", NativeReflection.Instance);
        private static readonly MethodInfo ImageHandle = NativeReflection.Getter(typeof(UIImage), "UIImageHandle", NativeReflection.Instance);
        private static readonly MethodInfo GetDrawable = typeof(UIManager).GetMethod("GetDrawableProperty", NativeReflection.Static,
            null, new[] { typeof(uint), typeof(uint), typeof(uint) }, null);
        private static readonly FieldInfo PauseModeField = typeof(ModalDialog).GetField("mPauseMode", NativeReflection.Instance);

        internal static HudController GetHud()
        {
            return (HudController)NativeReflection.Call(HudInstance, null, null, "HudController.Instance");
        }

        internal static SimDisplay GetSimDisplay()
        {
            return (SimDisplay)NativeReflection.Call(SimDisplayInstance, null, null, "SimDisplay.Instance");
        }

        internal static WindowBase GetSimologyPanel()
        {
            return (WindowBase)NativeReflection.Call(SimologyInstance, null, null, "SimologyPanel.Instance");
        }

        internal static Delegate BindInfoStateHandler(Action<InfoState> callback)
        {
            if (HudStateChanged == null)
            {
                throw new MissingMemberException("HudController.InfoStateChange");
            }
            return Delegate.CreateDelegate(HudStateChanged.EventHandlerType, callback.Target, callback.Method);
        }

        internal static void WatchInfoState(HudController hud, Delegate handler, bool add)
        {
            Watch(HudStateChanged, hud, handler, add, "HudController.InfoStateChange");
        }

        internal static void WatchShutdown(WindowBase window, UIEventHandler<UIEventArgs> handler, bool add)
        {
            Watch(WindowShutdown, window, handler, add, "WindowBase.InternalWindowShutdown");
        }

        private static void Watch(EventInfo evt, object target, Delegate handler, bool add, string member)
        {
            MethodInfo accessor = evt == null ? null : (add ? evt.GetAddMethod(true) : evt.GetRemoveMethod(true));
            NativeReflection.Call(accessor, target, new object[] { handler }, (add ? "Adding " : "Removing ") + member);
        }

        internal static bool HasLayout(Layout layout)
        {
            return layout != null && (uint)NativeReflection.Call(LayoutHandle, layout, null, "Layout.LayoutHandle") != 0;
        }

        internal static bool HasImage(UIImage image)
        {
            return image != null && (uint)NativeReflection.Call(ImageHandle, image, null, "UIImage.UIImageHandle") != 0;
        }

        internal static DrawableBase DialogDrawable(WindowBase window)
        {
            const uint drawableProperty = 0xEEC1B007;
            object handle = NativeReflection.Call(WindowHandle, window, null, "WindowBase.WinHandle");
            return (DrawableBase)NativeReflection.Call(GetDrawable, null, new object[] { handle, drawableProperty, 0u },
                "UIManager.GetDrawableProperty(uint,uint,uint)");
        }

        internal static void DisableDialogPause(ModalDialog dialog)
        {
            if (PauseModeField == null)
            {
                throw new MissingFieldException("ModalDialog.mPauseMode");
            }
            PauseModeField.SetValue(dialog, ModalDialog.PauseMode.NoPause);
        }
    }

    internal static class NativeReflection
    {
        internal const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        internal const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        internal static MethodInfo Getter(Type type, string name, BindingFlags flags)
        {
            PropertyInfo property = type == null ? null : type.GetProperty(name, flags);
            return property == null ? null : property.GetGetMethod(true);
        }

        internal static object Call(MethodInfo method, object target, object[] args, string member)
        {
            if (method == null)
            {
                throw new MissingMethodException(member);
            }
            try
            {
                return method.Invoke(target, args);
            }
            catch (TargetInvocationException error)
            {
                ResetException reset = error.InnerException as ResetException;
                if (reset != null)
                {
                    throw reset;
                }
                throw;
            }
        }

        internal static object Field(FieldInfo field, object target, string member)
        {
            if (field == null)
            {
                throw new MissingFieldException(member);
            }
            return field.GetValue(target);
        }
    }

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

    internal interface IAbilityChoiceDetails
    {
        List<ChoiceRun> Details { get; }
        string Reason { get; }
    }

    internal interface IAbilityChoiceOrder
    {
        int Order { get; }
    }

    internal enum ChoiceFilter { Ready, Unlocked, All }

    internal delegate List<IAbilityChoice> ChoiceSource(ChoiceFilter filter);

    // Reuse the native rewards-shop layout without running its purchase controller.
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

            if (detailed) table.Area = new Rect(Left, TableTop, Right, TableTop + HeaderHeight + RowHeight * FilteredRows);
            table.SelectableRows = true;
            table.NumSelectableRows = 1;
            table.Sortable = false;
            table.GridLinesVisible = false;
            table.ColumnDividerSpace = false;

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
                sortColumn = metadata != null ? 1 : 0;
                shown = Ordered(choices);
            }

            if (metadata != null && (detailed || template is IAbilityChoiceOrder)) BuildSortHeader();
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

        // Restore a five-row viewport after native sizing shrinks it for short or empty lists.
        private void FitTable()
        {
            table.Area = new Rect(Left, TableTop, Right, TableTop + HeaderHeight + RowHeight * FilteredRows);
            table.InternalGrid.Area = new Rect(0f, HeaderHeight, 710f, HeaderHeight + RowHeight * FilteredRows);
            table.InternalGrid.Visible = true;
            table.InternalGrid.DrawPastLastRow = true;
            Rect scroll = table.VScrollBar.Area;
            table.VScrollBar.Area = new Rect(scroll.TopLeft.x, HeaderHeight, scroll.BottomRight.x, HeaderHeight + RowHeight * FilteredRows);
        }

        private void BuildSortHeader()
        {
            sortLayout = UIManager.LoadLayoutAndAddToWindow(NativeLayouts.Key(NativeLayouts.ChoiceSortHeader), UICategory.Dialogs);
            WindowBase root = NativeLayouts.Root<WindowBase>(sortLayout, NativeLayouts.ChoiceSortHeader);
            Reparent(root, mModalDialogWindow);
            sortRoot = root;
            float headerTop = detailed ? TableTop : 68f;
            root.Area = new Rect(Left, headerTop, Left + ColumnWidths[0] + ColumnWidths[1] + ColumnWidths[2], headerTop + HeaderHeight);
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
                sortButtons[i].Area = new Rect(Left + cell.TopLeft.x, headerTop, Left + cell.BottomRight.x, headerTop + HeaderHeight);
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

        private int Compare(IAbilityChoice firstText, IAbilityChoice secondText)
        {
            int order = 0;
            if (sortColumn == 1)
            {
                IAbilityChoiceOrder first = firstText as IAbilityChoiceOrder, second = secondText as IAbilityChoiceOrder;
                if (first != null && second != null) order = first.Order.CompareTo(second.Order);
            }
            else if (sortColumn == 2) order = String.Compare(firstText.Body, secondText.Body, StringComparison.CurrentCulture);
            if (order == 0) order = String.Compare(firstText.Name, secondText.Name, StringComparison.CurrentCulture);
            return descending ? -order : order;
        }

        private void Refill(List<IAbilityChoice> choices)
        {
            IAbilityChoice previous = Selected();
            shown = Ordered(choices);
            table.SelectedItem = -1;
            Populate(table, shown);
            if (detailed) { table.Flush(); FitTable(); Dim(); }
            int index = -1;
            for (int i = 0; i < shown.Count && previous != null; i++)
                if (Object.ReferenceEquals(shown[i], previous)) { index = i; break; }
            table.SelectedItem = index;
            ShowDetails(index < 0 ? null : shown[index]);
            ShowSortState(); // native Flush can restack table controls
        }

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
        // Hide unused donor controls but retain full-size backgrounds.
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
        // Find the donor title by position because its caption changes with the game's language.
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
            choices.Sort(delegate(IAbilityChoice first, IAbilityChoice second) { return String.Compare(first.Name, second.Name, StringComparison.CurrentCulture); });
            using (AbilityChoiceDialog dialog = new AbilityChoiceDialog(choices, titleKey, columnKey, acceptKey, promptKey))
                return Run(dialog);
        }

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

    internal static class ActionMenuRules
    {
        internal static bool MagicalType(string name)
        {
            if (String.IsNullOrEmpty(name)) return false;
            if (name == typeof(global::Sims3.Gameplay.Objects.Arcana.UnclaimGrimoire.Definition).FullName) return true;
            if (name.StartsWith("Sims3.Gameplay.", StringComparison.Ordinal))
                return name.IndexOf("Fairy", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("Genie", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("+ICanFly+", StringComparison.Ordinal) >= 0
                    || name.IndexOf("ConjureApple", StringComparison.Ordinal) >= 0
                    || name.IndexOf("MagicWand+", StringComparison.Ordinal) >= 0;
            if (!name.StartsWith("Arcana.", StringComparison.Ordinal)) return false;
            foreach (string key in new string[] { "Fairy", "Genie", "WitchSimCast", "TargetSpell", "NativeSpellCast", "KnowledgeSpellDefinition",
                "InnateAbilityDefinition", "StudySpells", "OpenGrimoire", "ResearchEnchantments", "LampRetreat", "GrantWish", "HeartsDesire", "DelicateCasting", "AbsorbEmotion",
                "ManifestSeed", "BottleEmotion", "DrinkBottledEmotion", "ProjectEmotion", "EnchantedGrove", "InfluenceRelationship", "TwistFortune", "LastingFeelings" })
                if (name.IndexOf(key, StringComparison.Ordinal) >= 0) return true;
            return false;
        }
    }

    internal static class OccultActionIcons
    {
        internal static ResourceKey For(Sim actor)
        {
            CasterKind kind;
            if (!MagicCasters.TryKind(actor, out kind)) return new ResourceKey();
            ulong image = kind == CasterKind.Genie ? OccultAssetData.GenieActionIcon
                : kind == CasterKind.Fairy ? OccultAssetData.FairyActionIcon : OccultAssetData.WitchActionIcon;
            return new ResourceKey(image, 0x2F7D0004, 0);
        }
        internal static ThumbnailKey Thumbnail(Sim actor)
        { return new ThumbnailKey(For(actor), ThumbnailSize.Large); }
    }

    // Set the native icon fields, then rerun the game's layout to size each menu item.
    internal static class OccultPieMenu
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly FieldInfo Current = typeof(Sims3.UI.Hud.PieMenu).GetField("mCurrent", Members);
        private static readonly FieldInfo Positions = typeof(Sims3.UI.Hud.PieMenu).GetField("mPositionStack", Members);
        private static readonly FieldInfo PositionTop = typeof(Sims3.UI.Hud.PieMenu).GetField("mPositionStackPtr", Members);
        private static readonly FieldInfo Buttons = typeof(Sims3.UI.Hud.PieMenu).GetField("mItemButtons", Members);
        private static readonly MethodInfo Layout = typeof(Sims3.UI.Hud.PieMenu).GetMethod("SetupPieMenuButtons", Members,
            null, new Type[] { typeof(MenuItem), typeof(Vector2), typeof(bool) }, null);
        private const int ReturnButton = 12;
        private static WindowBase observed;
        private static MenuItem laidOut;
        private static bool busy;

        internal static void Start()
        {
            Stop();
            Sims3.UI.Hud.PieMenu.MenuItemHighlighted += OnHighlight;
            observed = UIManager.GetMainWindow();
            if (observed != null) observed.Tick += OnTick;
        }

        internal static void Stop()
        {
            Sims3.UI.Hud.PieMenu.MenuItemHighlighted -= OnHighlight;
            if (observed != null && !observed.Disposed) observed.Tick -= OnTick;
            observed = null;
            laidOut = null;
        }

        private static bool Magical(MenuItem item, int depth)
        {
            if (item == null || depth > 8) return false;
            InteractionObjectPair pair = item.mTag as InteractionObjectPair;
            if (pair != null)
            {
                InteractionDefinition definition = pair.InteractionDefinition;
                if (definition == null) return false;
                if (ActionMenuRules.MagicalType(definition.GetType().FullName)) return true;
                return FairyMenuRules.IsFairyAction(definition.GetType().FullName, FairyMenu.ActionKey(definition));
            }
            Sim actor = Sim.ActiveActor;
            if (item.mName == JournalText.Get("Arcana.Fairy.Menu")
                || actor != null && item.mName == GenieMenu.Root(actor.IsFemale)) return true;
            if (item.ChildCount == 0) return false;
            foreach (MenuItem child in item) if (!Magical(child, depth + 1)) return false;
            return true;
        }

        private static bool Replaceable(MenuItem.IconStyle style)
        {
            return style == MenuItem.IconStyle.None || style == MenuItem.IconStyle.Trait
                || style == MenuItem.IconStyle.CustomThumbnail || style == MenuItem.IconStyle.Immediate;
        }

        private static void OnHighlight(MenuItem item, bool focused) { OnTick(null, null); }

        private static void OnTick(WindowBase sender, UIEventArgs args)
        {
            if (busy) return;
            try
            {
                Sims3.UI.Hud.PieMenu menu = Sims3.UI.Hud.PieMenu.Instance;
                if (menu == null || !menu.Visible) { laidOut = null; return; }
                MenuItem level = Current == null ? null : Current.GetValue(menu) as MenuItem;
                if (level == null || Object.ReferenceEquals(level, laidOut)) return;
                CasterKind kind;
                Sim actor = Sim.ActiveActor;
                if (!MagicCasters.TryKind(actor, out kind) || Layout == null || Positions == null || PositionTop == null) return;

                Vector2[] stack = Positions.GetValue(menu) as Vector2[];
                int top = (int)PositionTop.GetValue(menu);
                if (stack == null || top < 0 || top >= stack.Length) return;
                laidOut = level;
                ResourceKey icon = OccultActionIcons.For(actor);

                // Immediate only decides the click sound in PieMenu.SelectItem, so it is
                // switched to Trait for the layout pass and handed back afterwards.
                List<MenuItem> immediate = new List<MenuItem>();
                bool changed = false;
                foreach (MenuItem child in level)
                {
                    if (!Magical(child, 0) || !Replaceable(child.mIconStyle)) continue;
                    if (child.mIconStyle == MenuItem.IconStyle.Immediate) immediate.Add(child);
                    if (child.mIconStyle != MenuItem.IconStyle.Trait || child.mIconKey != icon) changed = true;
                    child.mIconStyle = MenuItem.IconStyle.Trait;
                    child.mIconKey = icon;
                }
                if (!changed) return;
                busy = true;
                try { Relayout(menu, level); }
                finally
                {
                    foreach (MenuItem child in immediate) child.mIconStyle = MenuItem.IconStyle.Immediate;
                    busy = false;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.ReportOnce("Occult pie-menu presentation", error); }
        }

        // Reuse the current position when rerunning native layout so Back navigation keeps its stack.
        private static void Relayout(Sims3.UI.Hud.PieMenu menu, MenuItem level)
        {
            Vector2[] stack = Positions.GetValue(menu) as Vector2[];
            int top = (int)PositionTop.GetValue(menu);
            if (stack == null || top < 0 || top >= stack.Length) return;
            Window[] buttons = Buttons == null ? null : Buttons.GetValue(menu) as Window[];
            bool keepReturn = buttons != null && buttons.Length > ReturnButton && buttons[ReturnButton] != null
                && buttons[ReturnButton].Visible;
            PositionTop.SetValue(menu, top - 1);
            try { Layout.Invoke(menu, new object[] { level, stack[top], keepReturn }); }
            finally { PositionTop.SetValue(menu, top); }
        }
    }

    internal sealed class OccultMeter : IDisposable
    {
        private readonly FairyNeedsHud fairyNeeds = new FairyNeedsHud();
        private const string BarName = "mMagicMotiveBarWindow";
        private const string FillControlName = "mMagicMotiveSizeControlWin";
        private const string FillReferenceName = "mMagicMotiveSizeReferenceWin";
        private static readonly FieldInfo BarField = typeof(SimDisplay).GetField(BarName, NativeReflection.Instance);
        private static readonly FieldInfo FillControlField = typeof(SimDisplay).GetField(FillControlName, NativeReflection.Instance);
        private static readonly FieldInfo FillReferenceField = typeof(SimDisplay).GetField(FillReferenceName, NativeReflection.Instance);
        private static readonly Type MotivesPanelType = typeof(HudController).Assembly.GetType("Sims3.UI.Hud.MotivesPanel");
        private static readonly MethodInfo MotivesPanelInstance = NativeReflection.Getter(MotivesPanelType, "Instance", NativeReflection.Static);
        private static readonly Dictionary<OccultTypes, UIImage> icons = new Dictionary<OccultTypes, UIImage>();
        private static UIImage nativeIcon;
        private static bool hudReplaced;
        private Window glyph;
        private ImageDrawable glyphImage;
        private IconDrawable glyphIcon;
        private UIImage originalImage;
        private Color originalIconShade;
        private bool custom;
        private OccultTypes active;

        private IHudModel model;
        private WeakReference nativeDisplay, nativeMotives;
        private WindowBase shown;
        private Window fill;
        private Color originalShade;
        private string originalTooltip;
        private string tooltip;
        private string nativeTip;
        private bool sharedShown;
        private bool poolShown;
        private bool queued, updating;
        private bool disposed;

        internal void RefreshNow()
        {
            UpdateSafely(false);
        }

        internal void Refresh()
        {
            if (queued || disposed)
            {
                return;
            }

            queued = true;
            JournalBootstrap.RunLater(delegate
            {
                queued = false;
                if (!disposed)
                {
                    UpdateSafely(false);
                }
            });
        }

        private void UpdateSafely(bool notifying)
        {
            if (disposed || updating) return;
            updating = true;
            try
            {
                if (Connect() && notifying) Refresh();
                try { fairyNeeds.Update(model); }
                catch (ResetException) { throw; }
                catch (Exception error) { JournalBootstrap.ReportOnce("Updating Fairy needs HUD", error); }
                Update();
            }
            catch (ResetException)
            {
                throw;
            }
            catch (Exception error)
            {
                JournalBootstrap.ReportOnce("Showing the occult meter", error);
            }
            finally { updating = false; }
        }

        private bool Connect()
        {
            IResponder responder = Responder.Instance;
            IHudModel current = responder == null ? null : responder.HudModel;
            bool modelChanged = model != current;
            bool hudChanged = Track(ref nativeDisplay, current == null ? null : ReadSimDisplay())
                | Track(ref nativeMotives, current == null ? null : ReadMotivesPanel());
            if (!modelChanged && !hudChanged)
            {
                return false;
            }

            if (model != null && modelChanged) Unsubscribe(model);
            model = current;
            if (model == null)
            {
                return false;
            }
            Unsubscribe(model);
            model.SimChanged += OnSimChanged;
            model.OccultUpdated += OnOccultUpdated;
            model.SimMotivesChanged += OnMotivesChanged;
            return true;
        }

        private void Unsubscribe(IHudModel target)
        {
            target.SimChanged -= OnSimChanged;
            target.OccultUpdated -= OnOccultUpdated;
            target.SimMotivesChanged -= OnMotivesChanged;
        }

        private void Disconnect()
        {
            nativeDisplay = null;
            nativeMotives = null;
            if (model != null)
            {
                Unsubscribe(model);
                model = null;
            }
        }

        private static bool Track(ref WeakReference tracked, object instance)
        {
            object previous = tracked == null ? null : tracked.Target;
            if (ReferenceEquals(previous, instance))
            {
                return false;
            }
            tracked = instance == null ? null : new WeakReference(instance);
            return instance != null;
        }

        private static object ReadSimDisplay()
        {
            try { return NativeUi.GetSimDisplay(); }
            catch (ResetException) { throw; }
            catch (Exception) { return null; }
        }

        private static object ReadMotivesPanel()
        {
            if (MotivesPanelInstance == null) return null;
            try { return NativeReflection.Call(MotivesPanelInstance, null, null, "MotivesPanel.Instance"); }
            catch (ResetException) { throw; }
            catch (Exception) { return null; }
        }

        private void Update()
        {
            SimDisplay display = NativeUi.GetSimDisplay();
            if (display == null || model == null)
            {
                return;
            }

            WindowBase bar = ReadWindow(display, BarField, BarName);
            if (bar == null || bar.Disposed)
            {
                throw new InvalidOperationException("The HUD magic meter window was not found.");
            }

            ObjectGuid simId;
            OccultTypes type = OccultAssetData.Primary(SimIdentity.ReadOccults(model, out simId));
            if (type == OccultTypes.None)
            {
                bool hide = custom;
                Restore();
                if (hide) bar.Visible = false;
                return;
            }
            bool changed = shown != bar || active != type;
            if (changed)
            {
                Restore();
                Attach(bar);
                active = type;
            }
            custom = OccultEnergy.For(type) != null;
            uint accent = OccultAssetData.Accent(type);
            if (fill.ShadeColor.ARGB != accent)
            {
                fill.ShadeColor = new Color(accent);
            }
            if (changed)
            {
                tooltip = PowerTooltip(type);
                nativeTip = tooltip == null ? bar.TooltipText : null;
                sharedShown = false;
            }
            Sim selected = MagicLifecycle.CastingInstalled && (type == OccultTypes.Witch || type == OccultTypes.Fairy || type == OccultTypes.Genie) ? GameSim(simId) : null;
            Sim partner;
            bool carries;
            float poolPower, poolCapacity;
            bool linked = SharedPower.ReadPool(selected, out partner, out poolPower, out poolCapacity, out carries);
            string line = linked ? SharedPower.PoolLine(partner, poolPower, poolCapacity) : SharedPower.UnpairedLine(carries);
            string basis = tooltip ?? nativeTip;
            if (tooltip != null || line != null || sharedShown)
            {
                bar.TooltipText = line == null ? basis : (string.IsNullOrEmpty(basis) ? line : basis + "\n\n" + line);
                sharedShown = line != null;
            }
            if (custom || linked)
            {
                bar.Visible = true;
                Fill(display, simId, linked ? poolPower / poolCapacity : -1f);
            }
            else if (poolShown && selected != null && type == OccultTypes.Witch)
            {
                CastingRules rules = MagicCasters.ReadRules(selected);
                if (rules.Capacity > 0f) Fill(display, simId, MagicCasters.PersonalPower(selected, rules) / rules.Capacity);
            }
            poolShown = linked;
            if (changed) UpdateIcon(type);
        }

        private static Sim GameSim(ObjectGuid id)
        {
            return Sims3.Gameplay.Abstracts.GameObject.GetObject(id) as Sim;
        }

        private static string PowerTooltip(OccultTypes type)
        {
            switch (type)
            {
                case OccultTypes.Mermaid: return JournalText.Get("Arcana.Hud.Power.Tooltip.Mermaid");
                case OccultTypes.Vampire: return JournalText.Get("Arcana.Hud.Power.Tooltip.Vampire");
                case OccultTypes.Werewolf: return JournalText.Get("Arcana.Hud.Power.Tooltip.Werewolf");
                case OccultTypes.Ghost: return JournalText.Get("Arcana.Hud.Power.Tooltip.Ghost");
                case OccultTypes.Fairy: return JournalText.Get("Arcana.Hud.Power.Tooltip.Fairy");
                case OccultTypes.Genie: return JournalText.Get("Arcana.Hud.Power.Tooltip.Genie");
                default: return null;
            }
        }

        private void UpdateIcon(OccultTypes type)
        {
            ResourceKey key;
            if (!OccultAssetData.TryGetIcon(type, out key)) return;
            try
            {
                Window found = FindIcon(shown);
                if (found == null)
                {
                    throw new InvalidOperationException("The HUD meter has no unique icon control.");
                }
                UIImage replacement = UIManager.LoadUIImage(key);
                if (!NativeUi.HasImage(replacement))
                {
                    throw new InvalidOperationException("The embedded " + type + " HUD icon resource could not be loaded.");
                }
                glyph = found;
                glyphImage = glyph.Drawable as ImageDrawable;
                glyphIcon = glyph.Drawable as IconDrawable;
                originalImage = ReadIcon(glyph);
                if (nativeIcon == null && NativeUi.HasImage(originalImage))
                {
                    nativeIcon = originalImage;
                }
                originalIconShade = glyph.ShadeColor;
                SetIcon(replacement);
                hudReplaced = true;
                glyph.ShadeColor = new Color(0xFFFFFFFF);
                glyph.Invalidate();
            }
            catch (ResetException)
            {
                throw;
            }
            catch (Exception error)
            {
                JournalBootstrap.ReportOnce("Replacing the occult meter icon", error);
            }
        }

        private static Window FindIcon(WindowBase parent)
        {
            Window icon = null;
            Window image = null;
            int icons = 0;
            int images = 0;
            for (uint index = 0; ; index++)
            {
                WindowBase child = parent.GetChildByIndex(index);
                if (child == null) break;
                Window window = child as Window;
                if (window == null || window.Disposed) continue;
                if (window.Drawable is IconDrawable)
                {
                    icon = window;
                    icons++;
                }
                else if (window.Drawable is ImageDrawable)
                {
                    Rect area = window.Area;
                    if (area.TopLeft.x < 0 && area.BottomRight.x > 0 &&
                        area.Width > 0 && area.Width < parent.Area.Width / 2)
                    {
                        image = window;
                        images++;
                    }
                }
            }
            if (icons == 1) return icon;
            return icons == 0 && images == 1 ? image : null;
        }

        internal static UIImage MeterIcon(OccultTypes type)
        {
            if (type == OccultTypes.None)
            {
                return null;
            }

            UIImage image;
            if (icons.TryGetValue(type, out image))
            {
                return image;
            }

            ResourceKey key;
            if (OccultAssetData.TryGetIcon(type, out key))
            {
                image = UIManager.LoadUIImage(key);
                if (!NativeUi.HasImage(image))
                {
                    image = null;
                }
                icons[type] = image;
                return image;
            }

            if (nativeIcon == null && !hudReplaced)
            {
                SimDisplay display = NativeUi.GetSimDisplay();
                WindowBase bar = display == null ? null : ReadWindow(display, BarField, BarName);
                Window found = bar == null || bar.Disposed ? null : FindIcon(bar);
                UIImage current = found == null ? null : ReadIcon(found);
                if (NativeUi.HasImage(current))
                {
                    nativeIcon = current;
                }
            }
            return nativeIcon;
        }

        private static UIImage ReadIcon(Window window)
        {
            IconDrawable icon = window.Drawable as IconDrawable;
            if (icon != null) return icon.Image;
            ImageDrawable image = window.Drawable as ImageDrawable;
            return image == null ? null : image.Image;
        }

        private void SetIcon(UIImage image)
        {
            if (glyphIcon != null) glyphIcon.Image = image;
            else if (glyphImage != null) glyphImage.Image = image;
        }

        private void Attach(WindowBase bar)
        {
            fill = NativeLayouts.Require<Window>(bar, NativeLayouts.MagicBar);
            originalShade = fill.ShadeColor;
            originalTooltip = bar.TooltipText;
            shown = bar;
        }

        private void Fill(SimDisplay display, ObjectGuid id, float fraction)
        {
            WindowBase control = ReadWindow(display, FillControlField, FillControlName);
            WindowBase reference = ReadWindow(display, FillReferenceField, FillReferenceName);
            if (control == null || reference == null)
            {
                return;
            }

            Rect area = control.Area;
            OccultEnergy energy = OccultEnergy.For(active);
            if (fraction < 0f)
            {
                if (energy == null) return;
                fraction = energy.Get(id) / OccultEnergy.Max;
            }
            float right = area.TopLeft.x + reference.Area.Width * Math.Max(0f, Math.Min(1f, fraction));
            control.Area = new Rect(area.TopLeft, new Vector2(right, area.BottomRight.y));
        }

        private void Restore()
        {
            if (shown == null)
            {
                return;
            }

            if (!shown.Disposed)
            {
                shown.TooltipText = originalTooltip;
                if (glyph != null && !glyph.Disposed)
                {
                    SetIcon(originalImage);
                    glyph.ShadeColor = originalIconShade;
                    glyph.Invalidate();
                }
                if (fill != null && !fill.Disposed)
                {
                    fill.ShadeColor = originalShade;
                }
            }
            glyph = null;
            glyphImage = null;
            glyphIcon = null;
            originalImage = null;
            hudReplaced = false;
            custom = false;
            active = OccultTypes.None;
            fill = null;
            shown = null;
        }

        private static WindowBase ReadWindow(SimDisplay display, FieldInfo field, string member)
        {
            return (WindowBase)NativeReflection.Field(field, display, "SimDisplay." + member);
        }

        private void OnSimChanged(ObjectGuid id)
        {
            UpdateSafely(true);
        }

        private void OnOccultUpdated()
        {
            UpdateSafely(true);
        }

        private void OnMotivesChanged(SimInfo info)
        {
            UpdateSafely(true);
            if (poolShown) Refresh();
        }

        public void Dispose()
        {
            disposed = true;

            Disconnect();
            try
            {
                try { fairyNeeds.Dispose(); }
                finally
                {
                    try
                    {
                        if (custom && shown != null && !shown.Disposed) shown.Visible = false;
                        Restore();
                    }
                    finally { icons.Clear(); nativeIcon = null; }
                }
            }
            catch (ResetException)
            {
                throw;
            }
            catch (Exception error)
            {
                JournalBootstrap.ReportOnce("Removing the occult meter", error);
            }
        }
    }

    internal sealed class OccultEnergy
    {
        internal const float Max = 100f;

        internal static readonly OccultEnergy Vampire = new OccultEnergy(100f);
        internal static readonly OccultEnergy Werewolf = new OccultEnergy(100f);
        internal static readonly OccultEnergy Genie = new OccultEnergy(100f, OccultTypes.Genie);
        internal static readonly OccultEnergy Fairy = new OccultEnergy(100f, OccultTypes.Fairy);
        internal static readonly OccultEnergy Mermaid = new OccultEnergy(100f);
        internal static readonly OccultEnergy Ghost = new OccultEnergy(100f);

        private readonly float start;
        private readonly OccultTypes caster;

        private OccultEnergy(float start) : this(start, OccultTypes.None) { }

        private OccultEnergy(float start, OccultTypes caster)
        {
            this.start = start;
            this.caster = caster;
        }

        internal static OccultEnergy For(OccultTypes type)
        {
            switch (type)
            {
                case OccultTypes.Vampire: return Vampire;
                case OccultTypes.Werewolf: return Werewolf;
                case OccultTypes.Genie: return Genie;
                case OccultTypes.Fairy: return MagicLifecycle.CastingInstalled ? Fairy : null;
                case OccultTypes.Mermaid: return Mermaid;
                case OccultTypes.Ghost: return Ghost;
                default: return null;
            }
        }

        internal float Get(ObjectGuid id)
        {
            if (caster == OccultTypes.None) return start;
            IScriptProxy proxy = Simulator.GetProxy(id);
            Sim sim = proxy == null ? null : proxy.Target as Sim;
            if (sim == null) return start;
            if (caster == OccultTypes.Genie) return GeniePower.Get(sim.SimDescription) / GeniePower.CapacityOf(sim.SimDescription) * Max;
            CastingRules rules = MagicCasters.ReadRules(sim);
            return rules.Capacity <= 0f ? 0f : Math.Max(0f, Math.Min(1f, FairyPower.Get(sim, rules) / rules.Capacity)) * Max;
        }
    }
}
