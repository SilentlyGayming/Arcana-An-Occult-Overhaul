namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Collections.Generic;
    using global::Sims3.SimIFace;
    using global::Sims3.UI.Hud;
    using global::Sims3.UI;

    internal sealed class StatusHeader
    {
        private sealed class Row
        {
            internal readonly StatusField Field = new StatusField();
            internal Window Icon;
            internal ImageDrawable IconImage;
            internal UIImage DefaultIcon;
            internal UIImage ShownIcon;
            internal Text Label;
            internal Text Value;
            internal Window Gloss, Fill, FillClip, Track;
            internal BarSparkles Sparkles;
            internal bool Shown;
        }

        private readonly JournalWindow journal;
        private readonly Window panel;
        private readonly Row progress = new Row();
        private readonly Row power = new Row();
        private readonly List<WindowBase> controls = new List<WindowBase>();
        private StatusSource source;
        private float width;
        private int shape = -1;
        private bool visible = true;

        internal static StatusHeader Create(JournalWindow journal)
        {
            return journal.HasControl(NativeLayouts.StatusPanel) ? new StatusHeader(journal) : null;
        }

        private StatusHeader(JournalWindow journal)
        {
            this.journal = journal;
            panel = journal.Control<Window>(NativeLayouts.StatusPanel);
            controls.Add(panel);
            Bind(progress, NativeLayouts.StatusProgress);
            Bind(power, NativeLayouts.StatusPower);
            Show(false);
        }

        private void Bind(Row row, uint first)
        {
            row.Icon = journal.Control<Window>(first);
            row.IconImage = row.Icon.Drawable as ImageDrawable;
            row.DefaultIcon = row.IconImage == null ? null : row.IconImage.Image;
            row.ShownIcon = row.DefaultIcon;
            row.Label = journal.Label(first + 1, "", 0, 0, 1, 1);
            row.Value = journal.Label(first + 2, "", 0, 0, 1, 1);
            row.Gloss = journal.Control<Window>(first + 3);
            row.Fill = journal.Control<Window>(first + 4);
            row.FillClip = journal.Control<Window>(first + 6);
            row.FillClip.Clip = true;
            row.Track = journal.Control<Window>(first + 5);
            controls.Add(row.Icon);
            controls.Add(row.Label);
            controls.Add(row.Value);
            controls.Add(row.Gloss);
            controls.Add(row.Track);
            if (journal.HasControl(first + 8))
            {
                row.Sparkles = new BarSparkles(journal, first + 8);
            }
        }

        internal bool Visible { get { return visible; } }
        internal StatusField PowerField { get { return visible && power.Field.Available ? power.Field : null; } }

        internal void Refresh(SimIdentity identity, IHudModel model, PowerSelection selection)
        {
            OccultTypes primary = identity == null ? OccultTypes.None : OccultAssetData.Primary(identity.Occults);
            OccultStatusProvider provider = OccultStatusProvider.For(primary);
            if (provider == null)
            {
                source = null;
                Show(false);
                return;
            }

            if (source == null || source.Id != identity.Id)
            {
                source = new StatusSource(identity.Id, model.GetCurrentSimInfo());
            }
            else
            {
                source.Info = model.GetCurrentSimInfo();
            }

            progress.Field.Clear();
            power.Field.Clear();
            provider.ReadProgress(identity.Description, selection, progress.Field);
            provider.ReadPower(source, power.Field);
            SetIcon(progress.Field, primary, false);
            SetIcon(power.Field, primary, true);
            Show(true);
            int rows = (progress.Field.Available ? 1 : 0) + (power.Field.Available ? 2 : 0);
            if (rows != shape)
            {
                shape = rows;
                Layout(width);
            }
            uint tint = OccultAssetData.BarTint(primary);
            Apply(progress, tint);
            Apply(power, tint);
        }

        private static void SetIcon(StatusField field, OccultTypes type, bool powerRow)
        {
            if (!field.Available)
            {
                return;
            }
            ulong instance = OccultAssetData.StatusIcon(type, powerRow);
            if (instance == 0ul)
            {
                return;
            }
            UIImage icon = StatusReaders.StatusIcon(instance);
            if (icon != null)
            {
                field.Icon = icon;
            }
        }

        internal void Layout(float windowWidth)
        {
            width = windowWidth;
            if (!visible)
            {
                return;
            }

            int row = 0;
            PlaceRow(progress, progress.Field.Available ? row++ : -1);
            PlaceRow(power, power.Field.Available ? row++ : -1);
            float height = HeaderLayout.FirstRowCenter * 2f + Math.Max(0, row - 1) * HeaderLayout.RowPitch;
            journal.Place(panel, HeaderLayout.PanelLeft(width), HeaderLayout.PanelTop, HeaderLayout.PanelWidth, height);
            SetSliceScale(panel, journal.LayoutScale);
        }

        private void PlaceRow(Row row, int index)
        {
            if (index < 0)
            {
                return;
            }

            float center = HeaderLayout.RowCenter(index);
            journal.Place(row.Icon, HeaderLayout.IconLeft(width), center - HeaderLayout.IconSize / 2f,
                HeaderLayout.IconSize, HeaderLayout.IconSize);
            journal.Place(row.Label, HeaderLayout.LabelLeft(width), center - HeaderLayout.RowHeight / 2f,
                HeaderLayout.LabelWidth, HeaderLayout.RowHeight);
            journal.Place(row.Value, HeaderLayout.ValueLeft(width), center - HeaderLayout.RowHeight / 2f,
                HeaderLayout.ValueWidth, HeaderLayout.RowHeight);

            float x = HeaderLayout.BarLeft(width);
            float y = center - HeaderLayout.BarHeight / 2f;
            journal.Place(row.Track, x, y, HeaderLayout.BarWidth, HeaderLayout.BarHeight);
            journal.Place(row.Gloss, x, y, HeaderLayout.BarWidth, HeaderLayout.BarHeight);

            SetSliceScale(row.Track, journal.LayoutScale);
            SetSliceScale(row.Fill, journal.LayoutScale);
            SetSliceScale(row.Gloss, journal.LayoutScale);
        }

        private static void SetSliceScale(Window window, float scale)
        {
            StdDrawable drawable = window.Drawable as StdDrawable;
            if (drawable != null)
            {
                drawable.ScaleAmount = new Vector2(scale, scale);
            }
        }

        internal void RefreshBars()
        {
            FillBar(progress);
            FillBar(power);
        }

        private void FillBar(Row row)
        {
            if (!visible || !row.Field.Available)
            {
                HideFill(row);
                return;
            }

            HeaderMeterBounds bounds = new HeaderMeterBounds(row.Track.Area, row.Field.Fraction);
            if (bounds.Fill.Width <= 0f || bounds.Fill.Height <= 0f)
            {
                HideFill(row);
                return;
            }

            row.FillClip.Area = bounds.Fill;
            row.Fill.Area = bounds.FillArt;
            row.FillClip.Visible = true;
            if (row.Sparkles != null)
            {
                row.Sparkles.SetFill(bounds);
            }
        }

        private static void HideFill(Row row)
        {
            row.FillClip.Visible = false;
            if (row.Sparkles != null)
            {
                row.Sparkles.Stop();
            }
        }

        internal void StopAnimations()
        {
            if (power.Sparkles != null)
            {
                power.Sparkles.Stop();
            }
        }

        private void Apply(Row row, uint fill)
        {
            bool show = row.Field.Available;
            if (row.Shown != show)
            {
                row.Shown = show;
                row.Label.Visible = show;
                row.Value.Visible = show;
                row.Gloss.Visible = show;
                row.Track.Visible = show;
            }
            if (!show)
            {
                row.Icon.Visible = false;
                HideFill(row);
                return;
            }

            if (row.Label.Caption != row.Field.Label)
            {
                row.Label.Caption = row.Field.Label;
            }
            if (row.Value.Caption != row.Field.Caption)
            {
                row.Value.Caption = row.Field.Caption;
            }
            if (row.Fill.ShadeColor.ARGB != fill)
            {
                row.Fill.ShadeColor = new Color(fill);
                row.Fill.Invalidate();
            }

            UIImage icon = row.Field.Icon ?? row.DefaultIcon;
            if (icon != row.ShownIcon && row.IconImage != null)
            {
                row.ShownIcon = icon;
                row.IconImage.Image = icon;
                row.Icon.Invalidate();
            }
            row.Icon.Visible = icon != null;
            FillBar(row);
        }

        private void Show(bool show)
        {
            if (visible == show)
            {
                return;
            }

            visible = show;
            foreach (WindowBase control in controls)
            {
                control.Visible = show;
            }
            progress.Shown = show;
            power.Shown = show;
            if (!show)
            {
                shape = -1;
                HideFill(progress);
                HideFill(power);
            }
        }
    }
}

namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Collections.Generic;
    using global::Sims3.SimIFace;
    using global::Sims3.UI.Hud;
    using global::Sims3.UI;

    internal sealed class ModifierReading
    {
        internal static readonly ModifierReading None = new ModifierReading(0f, "", false, null);

        internal readonly float Percent;
        internal readonly string Condition;
        internal readonly OverviewTip Tip;
        private readonly bool available;
        private readonly string displayText;

        internal ModifierReading(float percent, string condition)
            : this(percent, condition, null)
        {
        }

        internal ModifierReading(float percent, string condition, OverviewTip tip)
            : this(percent, condition, !float.IsNaN(percent) && !float.IsInfinity(percent), tip)
        {
        }

        internal ModifierReading(float percent, string condition, OverviewTip tip, string displayText)
            : this(percent, condition, tip)
        {
            this.displayText = displayText;
        }

        private ModifierReading(float percent, string condition, bool available, OverviewTip tip)
        {
            Percent = percent;
            Condition = condition ?? "";
            Tip = tip;
            this.available = available;
        }

        internal bool Available { get { return available; } }

        internal string Text { get { return displayText ?? PercentText.Format(Percent, true); } }
    }

    internal delegate ModifierReading ModifierSource(OverviewContext context);

    internal static class AttributeSources
    {
        private sealed class Entry
        {
            internal readonly OccultTypes Species;
            internal readonly string Label;
            internal readonly ModifierSource Source;

            internal Entry(OccultTypes species, string label, ModifierSource source)
            {
                Species = species;
                Label = label;
                Source = source;
            }
        }

        private const string RegenerationKey = "Arcana.Journal.Overview.Attributes.PowerRegeneration";
        private static readonly List<Entry> entries = new List<Entry>();

        internal static void Register(OccultTypes species, string label, ModifierSource source)
        {
            entries.Add(new Entry(species, label, source));
        }

        internal static void AddRows(OverviewContext context, OverviewData data)
        {
            UIImage icon = context.Power == null ? null : context.Power.Icon;
            string regenerationLabel = JournalText.Get(RegenerationKey);
            string englishRegeneration = JournalText.English(RegenerationKey);
            bool reportedRegeneration = false;
            int regenerationRow = -1;
            foreach (Entry entry in entries)
            {
                if (entry.Species != context.Primary)
                {
                    continue;
                }

                ModifierReading reading;
                try
                {
                    reading = entry.Source(context);
                }
                catch (ResetException)
                {
                    throw;
                }
                catch (Exception error)
                {
                    JournalBootstrap.ReportOnce("Reading " + entry.Label, error);
                    continue;
                }

                if (reading == null || !reading.Available)
                {
                    continue;
                }
                bool isRegeneration = entry.Label == englishRegeneration || entry.Label == regenerationLabel;
                string label = isRegeneration ? regenerationLabel : entry.Label;
                string name = reading.Condition.Length == 0 ? label
                    : JournalText.Format("Arcana.Common.WithQualifier", label, reading.Condition);
                data.Statistics.Add(new OverviewRow(icon, name, "", reading.Text, reading.Tip));
                if (isRegeneration)
                {
                    regenerationRow = data.Statistics.Count - 1;
                }
                reportedRegeneration |= isRegeneration;
            }
            if (!reportedRegeneration && context.Power != null && context.Power.Available)
            {
                data.Statistics.Add(new OverviewRow(icon, regenerationLabel, "", JournalText.Get("Arcana.Common.UnavailableValue")));
                regenerationRow = data.Statistics.Count - 1;
            }

            OverviewRow accuracy = AccuracySources.Row(context);
            if (accuracy != null)
            {
                data.Statistics.Insert(regenerationRow < 0 ? data.Statistics.Count : regenerationRow + 1, accuracy);
            }
        }
    }

    internal sealed class AccuracyReading
    {
        internal readonly float Overall;
        internal readonly string BaseLine;
        internal readonly TooltipModifier[] Modifiers;

        internal AccuracyReading(float overall, string baseLine, TooltipModifier[] modifiers)
        {
            Overall = overall;
            BaseLine = baseLine;
            Modifiers = modifiers;
        }
    }

    internal delegate AccuracyReading AccuracySource(OverviewContext context);

    internal static class AccuracySources
    {
        private static readonly Dictionary<OccultTypes, AccuracySource> sources = new Dictionary<OccultTypes, AccuracySource>();

        internal static void Register(OccultTypes species, AccuracySource source)
        {
            sources[species] = source;
        }

        private static bool Casts(OccultTypes species)
        {
            return species == OccultTypes.Witch || species == OccultTypes.Genie || species == OccultTypes.Fairy;
        }

        internal static OverviewRow Row(OverviewContext context)
        {
            if (!Casts(context.Primary))
            {
                return null;
            }

            AccuracyReading reading = Read(context);
            string label = JournalText.Get("Arcana.Journal.Overview.Attributes.Accuracy");
            string value = reading == null ? JournalText.Get("Arcana.Common.UnavailableValue") : PercentText.Format(reading.Overall, false);
            OverviewTip tip = reading == null ? null :
                new OverviewTip(label, JournalText.Get("Arcana.Journal.Overview.Accuracy.Tagline"), reading.BaseLine, reading.Modifiers);
            UIImage icon = context.Power == null ? null : context.Power.Icon;
            return new OverviewRow(icon, label, "", value, tip);
        }

        private static AccuracyReading Read(OverviewContext context)
        {
            AccuracySource source;
            if (!sources.TryGetValue(context.Primary, out source))
            {
                return null;
            }

            try
            {
                return source(context);
            }
            catch (ResetException)
            {
                throw;
            }
            catch (Exception error)
            {
                JournalBootstrap.ReportOnce("Reading Accuracy", error);
                return null;
            }
        }
    }
}
