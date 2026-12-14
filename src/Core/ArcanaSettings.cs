namespace Arcana
{
    using global::System;
    using global::System.Collections.Generic;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.Gameplay.Core;
    using global::Sims3.Gameplay.Interactions;
    using global::Sims3.Gameplay.Objects.RabbitHoles;
    using global::Sims3.SimIFace;
    using global::Sims3.UI;

    internal sealed class ArcanaSetting
    {
        internal readonly string Key, Category;
        internal readonly bool Default;
        internal ArcanaSetting(string key, bool value) : this(key, "General", value) { }
        internal ArcanaSetting(string key, string category, bool value)
        { Key = key; Category = category; Default = value; }
        internal string Title { get { return JournalText.Get("Arcana.Settings." + Key + ".Title"); } }
        internal string Description { get { return JournalText.Get("Arcana.Settings." + Key + ".Description"); } }
    }

    internal static class ArcanaSettingsCatalog
    {
        internal static readonly ArcanaSetting[] All = {
            new ArcanaSetting("AdultLethalMode", true), new ArcanaSetting("ClassicNames", true),
            new ArcanaSetting("RestrictAlchemy", true), new ArcanaSetting("EnchantedObjectSparkles", true)
        };
        internal static readonly string[] Categories = { "General", "Witches", "Genies", "Fairies" };

        internal static ArcanaSetting[] InCategory(int index)
        {
            List<ArcanaSetting> settings = new List<ArcanaSetting>();
            if (index >= 0 && index < Categories.Length)
                foreach (ArcanaSetting item in All)
                    if (item.Category == Categories[index]) settings.Add(item);
            return settings.ToArray();
        }
    }

    internal static class ArcanaSettingsStore
    {
        [PersistableStatic] internal static Dictionary<string, bool> sValues;
        [Persistable(false)] private static int generation;
        internal static int Generation { get { return generation; } }
        internal static void EnsureDefaults()
        {
            if (sValues == null) sValues = WorldStateOwnership.Own("settings", new Dictionary<string, bool>());
            foreach (ArcanaSetting setting in ArcanaSettingsCatalog.All)
                if (!sValues.ContainsKey(setting.Key)) sValues.Add(setting.Key, setting.Default);
        }
        internal static bool LethalityMode
        {
            get
            {
                bool enabled;
                return sValues == null || !sValues.TryGetValue("AdultLethalMode", out enabled) || enabled;
            }
        }
        internal static bool EnchantedObjectSparkles
        {
            get
            {
                bool enabled;
                return sValues == null || !sValues.TryGetValue("EnchantedObjectSparkles", out enabled) || enabled;
            }
        }
        internal static Dictionary<string, bool> Snapshot()
        { EnsureDefaults(); return new Dictionary<string, bool>(sValues); }
        internal static bool Commit(int session, Dictionary<string, bool> values)
        {
            if (session != generation || values == null) return false;
            EnsureDefaults();
            Dictionary<string, bool> next = new Dictionary<string, bool>(sValues);
            foreach (ArcanaSetting setting in ArcanaSettingsCatalog.All)
            {
                bool value;
                if (values.TryGetValue(setting.Key, out value)) next[setting.Key] = value;
            }
            sValues = WorldStateOwnership.Own("settings", next);
            if (!EnchantedObjectSparkles) JournalBootstrap.RunLater(delegate
            { if (!EnchantedObjectSparkles) EnchantmentSparkles.Clear(); });
            return true;
        }
        // Invalidates UI drafts on every world transition. Persisted values are not
        // cleared at load-start: the game's save deserializer owns that timing.
        internal static void EndSession() { generation++; }
        internal static void ClearAfterQuit() { sValues = null; }
    }

    internal sealed class ArcanaSettingsDraft
    {
        private readonly int generation;
        private readonly Dictionary<string, bool> staged;
        private bool completed;
        internal ArcanaSettingsDraft()
        { generation = ArcanaSettingsStore.Generation; staged = ArcanaSettingsStore.Snapshot(); }
        internal bool Get(ArcanaSetting setting)
        { bool value; return staged.TryGetValue(setting.Key, out value) ? value : setting.Default; }
        internal void Set(ArcanaSetting setting, bool enabled)
        { if (!completed) staged[setting.Key] = enabled; }
        internal void ResetDefaults()
        {
            if (completed) return;
            foreach (ArcanaSetting setting in ArcanaSettingsCatalog.All) staged[setting.Key] = setting.Default;
        }
        internal bool Confirm()
        {
            if (completed) return false;
            completed = true;
            return ArcanaSettingsStore.Commit(generation, staged);
        }
        internal void Cancel() { completed = true; }
    }

    internal sealed class ArcanaSettingsWindow : IDisposable
    {
        private readonly ArcanaSettingsDraft draft = new ArcanaSettingsDraft();
        private readonly Dictionary<Button, JournalAction> actions = new Dictionary<Button, JournalAction>();
        private readonly List<Button> order = new List<Button>();
        private Layout layout;
        private Dialog root;
        private WindowBase viewport;
        private JournalFrames frames;
        private JournalModal modal;
        private TabFaces faces;
        private TabFaces[] choiceFaces;
        private Color[] onShades, offShades;
        private Button[] tabs;
        private int page;
        private float scale = 1f;
        private bool disposed, closing, gone, watched;
        private int keyboard;
        internal bool IsOpen { get { return !disposed && !gone && root != null && !root.Disposed; } }
        internal void Open()
        {
            layout = UIManager.LoadLayoutAndAddToWindow(NativeLayouts.Key(NativeLayouts.Settings), UICategory.Dialogs);
            root = NativeLayouts.Root<Dialog>(layout, NativeLayouts.Settings);
            root.Visible = false; root.Topmost = false; root.ClickToFront = true; root.ShowCloseButton = false;
            Text(NativeLayouts.Title).Caption = JournalText.Get("Arcana.Settings.Heading");
            Text(NativeLayouts.JournalSimName).Caption = JournalText.Get("Arcana.Settings.Title");
            Text(NativeLayouts.OccultRank).Caption = JournalText.Get("Arcana.Settings.ConfirmationHint");
            tabs = new Button[ArcanaSettingsCatalog.Categories.Length];
            for (int i = 0; i < tabs.Length; i++)
            {
                int index = i;
                tabs[i] = Button(NativeLayouts.SettingsFirstTab + (uint)i);
                tabs[i].Caption = JournalText.Get("Arcana.Settings.Category." + ArcanaSettingsCatalog.Categories[i]);
                Bind(tabs[i], delegate { ShowPage(index); });
            }
            Button confirm = Button(NativeLayouts.Close), cancel = Button(NativeLayouts.Cancel);
            confirm.TooltipText = JournalText.Get("Arcana.Settings.Confirm");
            cancel.TooltipText = JournalText.Get("Arcana.Settings.Cancel");
            cancel.Visible = true;
            Bind(confirm, delegate { Finish(true); }); Bind(cancel, delegate { Finish(false); });
            for (int i = 0; i < ArcanaSettingsCatalog.All.Length; i++)
            {
                int row = i;
                uint id = NativeLayouts.SettingsFirstRow + (uint)i * NativeLayouts.SettingsRowStride;
                Button on = Button(id + 5), off = Button(id + 6);
                on.TooltipText = State(true); off.TooltipText = State(false);
                Bind(on, delegate { SetOption(row, true); });
                Bind(off, delegate { SetOption(row, false); });
            }
            Button reset = Button(NativeLayouts.SettingsReset);
            reset.Caption = JournalText.Get("Arcana.Settings.Reset");
            reset.TooltipText = JournalText.Get("Arcana.Settings.ResetTooltip");
            Bind(reset, delegate { draft.ResetDefaults(); RefreshRows(); });
            frames = JournalTheme.ApplyDialog(root); frames.Show(true);
            JournalTheme.StyleSettingsReset(reset);
            choiceFaces = new TabFaces[ArcanaSettingsCatalog.All.Length];
            onShades = new Color[choiceFaces.Length]; offShades = new Color[choiceFaces.Length];
            for (int i = 0; i < choiceFaces.Length; i++)
            {
                uint id = NativeLayouts.SettingsFirstRow + (uint)i * NativeLayouts.SettingsRowStride;
                Button on = Button(id + 5), off = Button(id + 6);
                JournalTheme.StyleSettingsChoice(on, confirm);
                JournalTheme.StyleSettingsChoice(off, cancel);
                JournalTheme.StyleSettingsTogglePair(on, off);
                onShades[i] = on.ShadeColor; offShades[i] = off.ShadeColor;
                choiceFaces[i] = new TabFaces(new[] { on, off });
            }
            faces = new TabFaces(tabs);
            viewport = root.Parent;
            if (viewport != null) viewport.AreaChange += OnResize;
            root.TriggerDown += OnTrigger;
            NativeUi.WatchShutdown(root, OnShutdown, true); watched = true;
            ShowPage(0);
            modal = new JournalModal(root); modal.Begin(); Focus();
        }
        private void SetOption(int row, bool value)
        {
            ArcanaSetting[] settings = ArcanaSettingsCatalog.InCategory(page);
            if (row >= 0 && row < settings.Length) { draft.Set(settings[row], value); RefreshRows(); }
        }
        private static string State(bool enabled)
        { return JournalText.Get(enabled ? "Arcana.Settings.Enabled" : "Arcana.Settings.Disabled"); }
        private Text Text(uint id) { return NativeLayouts.Require<Text>(root, id); }
        private Button Button(uint id) { return NativeLayouts.Require<Button>(root, id); }
        private void Bind(Button button, JournalAction action)
        {
            button.Visible = true; button.ButtonType = Sims3.UI.Button.ButtonTypes.Standard;
            actions.Add(button, action); order.Add(button); button.Click += OnClick;
        }
        private void OnClick(WindowBase sender, UIButtonClickEventArgs args)
        {
            if (!IsOpen || closing || (modal != null && modal.Covered)) return;
            JournalAction action; Button button = sender as Button;
            if (button != null && actions.TryGetValue(button, out action))
            { args.Handled = true; keyboard = order.IndexOf(button); action(); }
        }
        private void ShowPage(int index)
        {
            page = index;
            for (int i = 0; i < tabs.Length; i++) tabs[i].Selected = i == page;
            faces.Show(page);
            Text(NativeLayouts.SettingsHeader).Caption = JournalText.Get("Arcana.Settings.Category." + ArcanaSettingsCatalog.Categories[page]);

            ArcanaSetting[] options = ArcanaSettingsCatalog.InCategory(page);
            Text(NativeLayouts.SettingsHeader).Visible = options.Length > 0;
            for (int i = 0; i < ArcanaSettingsCatalog.All.Length; i++)
            {
                uint id = NativeLayouts.SettingsFirstRow + (uint)i * NativeLayouts.SettingsRowStride;
                for (uint rowIndex = 0; rowIndex <= 8; rowIndex++)
                    if (rowIndex != 4) NativeLayouts.Require<WindowBase>(root, id + rowIndex).Visible = i < options.Length;
            }
            RefreshRows(); LayoutWindow();
        }
        private void RefreshRows()
        {
            ArcanaSetting[] settings = ArcanaSettingsCatalog.InCategory(page);
            for (int i = 0; i < settings.Length; i++)
            {
                uint id = NativeLayouts.SettingsFirstRow + (uint)i * NativeLayouts.SettingsRowStride;
                ArcanaSetting setting = settings[i];
                bool value = draft.Get(setting);
                Text(id + 1).Caption = setting.Title;
                Text(id + 2).Caption = setting.Description;
                Text(id + 3).Caption = JournalText.Format("Arcana.Settings.Default", State(setting.Default));
                Text(id + 7).Caption = State(true); Text(id + 8).Caption = State(false);
                Button on = Button(id + 5), off = Button(id + 6);
                on.Selected = value; off.Selected = !value;
                choiceFaces[i].Show(value ? 0 : 1);
                on.ShadeColor = ChoiceShade(onShades[i], value);
                off.ShadeColor = ChoiceShade(offShades[i], !value);
                on.Invalidate(); off.Invalidate();
            }
        }
        private static Color ChoiceShade(Color native, bool selected)
        {
            if (selected) return native;
            uint argb = native.ARGB;
            uint alpha = (argb >> 24) * 3u / 4u;
            return new Color((argb & 0x00FFFFFFu) | (alpha << 24));
        }
        private void Place(uint id, float x, float y, float width, float height)
        { NativeLayouts.Require<WindowBase>(root, id).Area = NativeLayouts.Box(x * scale, y * scale, width * scale, height * scale); }
        private void ApplyTextStyles()
        {
            // Native styles participate in Tiny UI Fix's font scaling. When the
            // viewport forces a smaller dialog than the requested UI scale, use
            // the next native size down as well as shrinking the control boxes.
            bool compact = scale < NativeLayouts.UIScale() * 0.85f;
            uint heading = compact ? 0x062eae07u : 0x062eae0du;
            uint body = compact ? 0x062eae06u : 0x062eae07u;
            Text(NativeLayouts.Title).TextStyle = heading;
            Text(NativeLayouts.JournalSimName).TextStyle = heading;
            Text(NativeLayouts.SettingsHeader).TextStyle = heading;
            Text(NativeLayouts.OccultRank).TextStyle = body;
            Button(NativeLayouts.SettingsReset).TextStyle = body;
            foreach (Button tab in tabs) tab.TextStyle = body;
            uint optionTitle = compact ? 0x062eae0du : 0x062eae0eu;
            uint optionText = compact ? 0x062eae07u : 0x062eae0du;

            if (scale < NativeLayouts.UIScale() * 0.55f)
            { optionTitle = 0x062eae07u; optionText = 0x062eae06u; }
            for (int i = 0; i < ArcanaSettingsCatalog.All.Length; i++)
            {
                uint id = NativeLayouts.SettingsFirstRow + (uint)i * NativeLayouts.SettingsRowStride;
                Text(id + 1).TextStyle = optionTitle;
                Text(id + 2).TextStyle = optionText;
                Text(id + 3).TextStyle = optionText;
                Text(id + 7).TextStyle = optionText;
                Text(id + 8).TextStyle = optionText;
            }
        }
        private void SizeOptionGlyph(uint id, float glyphScale)
        {
            MultiDrawable layers = Button(id).Drawable as MultiDrawable;
            IconDrawable glyph = layers == null ? null : layers[1] as IconDrawable;
            if (glyph != null) glyph.Scale = glyphScale * scale;
        }
        private void LayoutWindow()
        {
            float width = WindowGeometry.Width, height = WindowGeometry.Height;
            Rect screen = UIManager.ScreenArea;
            scale = Math.Min(NativeLayouts.UIScale(), Math.Min(Math.Max(1f, screen.Width - 30f) / width, Math.Max(1f, screen.Height - 72f) / height));
            root.Area = NativeLayouts.Box(0, 0, (float)Math.Round(width * scale), (float)Math.Round(height * scale));
            root.CenterInParent(); root.Position = new Vector2((float)Math.Round(root.Area.TopLeft.x), Math.Max(4f, (float)Math.Round(root.Area.TopLeft.y - 24f * scale)));
            frames.Layout(scale);
            Place(NativeLayouts.Title, 48, 25, width - 96, 36);
            Place(NativeLayouts.JournalSimName, 48, 65, width - 96, 36);
            Place(NativeLayouts.SettingsReset, 48, height - 84, 230, 40);
            Place(NativeLayouts.OccultRank, 310, height - 84, width - 510, 40);
            for (int i = 0; i < tabs.Length; i++) Place(NativeLayouts.SettingsFirstTab + (uint)i, 41 + i * 146, 107, 137, 43);
            Place(NativeLayouts.Content, WindowGeometry.ContentLeft, WindowGeometry.ContentTop, WindowGeometry.ContentWidth, WindowGeometry.ContentHeight);
            Place(NativeLayouts.Close, width - 69, height - 69, 56, 56);
            Place(NativeLayouts.Cancel, width - 94, height - 55.5f, 29, 29);
            Place(NativeLayouts.SettingsHeader, 48, 158, width - 100, 40);
            float rowWidth = WindowGeometry.ContentWidth - 32;
            int count = ArcanaSettingsCatalog.InCategory(page).Length;
            const float rowsTop = 202f, gap = 14f;

            float rowsBottom = WindowGeometry.ContentBottom - 16f;
            float rowHeight = count > 0 ? (rowsBottom - rowsTop - gap * (count - 1)) / count : 0f;
            for (int i = 0; i < count; i++)
            {
                uint id = NativeLayouts.SettingsFirstRow + (uint)i * NativeLayouts.SettingsRowStride;
                float x = 40, y = rowsTop + i * (rowHeight + gap);
                bool compact = rowHeight < 175f;
                float toggleTop = (rowHeight - 116f) / 2f;
                Place(id, x, y, rowWidth, rowHeight);
                Place(id + 1, x + 20, y + (compact ? 8 : 12), rowWidth - 340, compact ? 38 : 48);
                Place(id + 2, x + 20, y + (compact ? 50 : 76), rowWidth - 340, rowHeight - (compact ? 86 : 138));
                Place(id + 3, x + 20, y + rowHeight - (compact ? 32 : 44), rowWidth - 340, compact ? 26 : 32);
                Place(id + 5, x + rowWidth - 256, y + toggleTop, 64, 64);
                Place(id + 6, x + rowWidth - 108, y + toggleTop, 64, 64);
                Place(id + 7, x + rowWidth - 288, y + toggleTop + 76, 128, 40);
                Place(id + 8, x + rowWidth - 140, y + toggleTop + 76, 128, 40);
                SizeOptionGlyph(id + 5, 1.35f);
                SizeOptionGlyph(id + 6, 1.275f);
            }
            ApplyTextStyles();
        }
        private void OnResize(WindowBase sender, UIAreaChangeEventArgs args) { if (IsOpen) LayoutWindow(); }
        internal void Focus()
        { if (IsOpen && !closing) { root.MoveToFront(); UIManager.SetFocus(InputContext.kICKeyboard, root); } }
        private void OnTrigger(WindowBase sender, UITriggerEventArgs args)
        {
            if (!IsOpen || closing || (modal != null && modal.Covered)) return;
            if (args.TriggerCode == 0x042B0001) { args.Handled = true; Finish(false); }
            else if (args.TriggerCode == 0x042B0000)
            {
                args.Handled = true;
                if (keyboard >= 0 && keyboard < order.Count && order[keyboard].Visible) actions[order[keyboard]]();
            }
            else if (args.TriggerCode == 0x042B0002 || args.TriggerCode == 0x042B0003 || args.TriggerCode == 0x042B0006)
            {
                args.Handled = true; int step = args.TriggerCode == 0x042B0002 ? 1 : -1;
                for (int i = 0; i < order.Count; i++)
                { keyboard = (keyboard + step + order.Count) % order.Count; if (order[keyboard].Visible && order[keyboard].Enabled) break; }
                UIManager.SetFocus(InputContext.kICKeyboard, order[keyboard]);
            }
        }
        private void OnShutdown(WindowBase sender, UIEventArgs args) { gone = true; Finish(false); }
        private void Finish(bool confirm)
        {
            if (closing || disposed) return; closing = true;
            try
            {
                if (confirm && ArcanaSettingsAccess.Allowed) draft.Confirm(); else draft.Cancel();
            }
            finally
            {
                try
                {
                    if (root != null && !root.Disposed) root.Visible = false;
                    if (modal != null) modal.End();
                }
                finally { JournalBootstrap.RunLater(ArcanaSettingsAccess.Close); }
            }
        }
        public void Dispose()
        {
            if (disposed) return; disposed = true; draft.Cancel();
            try { if (modal != null) modal.End(); }
            finally
            {
                try
                {
                    if (viewport != null && !viewport.Disposed) viewport.AreaChange -= OnResize;
                    if (root != null && !root.Disposed)
                    {
                        if (watched) NativeUi.WatchShutdown(root, OnShutdown, false);
                        root.TriggerDown -= OnTrigger; root.Visible = false;
                    }
                    foreach (Button button in order) if (!button.Disposed) button.Click -= OnClick;
                }
                finally { NativeLayouts.Release(layout, gone || (root != null && root.Disposed)); }
            }
        }
    }

    internal static class ArcanaSettingsAccess
    {
        private static bool active;
        private static ArcanaSettingsWindow window;
        internal static bool Allowed { get { return active && Cheats.sTestingCheatsEnabled; } }
        internal static void Start()
        {
            Stop(); active = true;
            ArcanaSettingsStore.EnsureDefaults();
        }
        internal static void Stop()
        {
            active = false;
            ArcanaSettingsStore.EndSession();
            Close();
        }
        internal static void Install(CityHall hall)
        {
            if (!active || hall == null || hall.HasBeenDestroyed) return;
            foreach (InteractionObjectPair pair in hall.Interactions)
                if (pair.InteractionDefinition is OpenArcanaSettings.Definition) return;
            hall.AddInteraction(OpenArcanaSettings.Singleton, true);
        }

        internal static void Open()
        {
            JournalBootstrap.RunLater(delegate
            {
                if (!Allowed) return;
                if (window != null && window.IsOpen) { window.Focus(); return; }
                if (UIManager.IsModal()) return;
                Close();
                try { window = new ArcanaSettingsWindow(); window.Open(); }
                catch (ResetException) { Close(); throw; }
                catch (Exception error) { Close(); JournalBootstrap.Report("Opening Arcana settings", error); }
            });
        }
        internal static void Close()
        {
            ArcanaSettingsWindow old = window; window = null;
            if (old != null) old.Dispose();
        }
    }

    public sealed class OpenArcanaSettings : ImmediateInteraction<Sim, CityHall>
    {
        public static readonly InteractionDefinition Singleton = new Definition();
        protected override bool Run()
        { if (!ArcanaSettingsAccess.Allowed) return false; ArcanaSettingsAccess.Open(); return true; }
        public sealed class Definition : ImmediateInteractionDefinition<Sim, CityHall, OpenArcanaSettings>
        {
            protected override string GetInteractionName(Sim actor, CityHall target, InteractionObjectPair pair)
            { return JournalText.Get("Arcana.Settings.Title"); }
            public override string[] GetPath(bool female) { return new[] { JournalText.Get("Arcana.Settings.Menu") }; }
            protected override bool Test(Sim actor, CityHall target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            { return !autonomous && target != null && !target.HasBeenDestroyed && ArcanaSettingsAccess.Allowed; }
        }
    }
}
