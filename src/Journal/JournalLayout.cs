namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::Sims3.SimIFace;

    internal static class HeaderLayout
    {
        internal const float PanelTop = 32f;
        internal const float PanelWidth = 388f;
        internal const float RightMargin = 36f;
        internal const float PanelGap = 12f;
        internal const float Padding = 12f;
        internal const float IconSize = 24f;
        internal const float IconGap = 8f;
        internal const float LabelWidth = 136f;
        internal const float LabelGap = 8f;
        internal const float BarWidth = 104f;
        internal const float BarHeight = 12f;
        internal const float BarGap = 8f;
        internal const float ValueWidth = 76f;
        internal const float RowHeight = 24f;
        internal const float RowPitch = 34f;
        internal const float FirstRowCenter = 19f;

        internal static float PanelRight(float windowWidth) { return windowWidth - RightMargin; }
        internal static float PanelLeft(float windowWidth) { return PanelRight(windowWidth) - PanelWidth; }
        internal static float RowCenter(int row) { return PanelTop + FirstRowCenter + row * RowPitch; }
        internal static float IconLeft(float windowWidth) { return PanelLeft(windowWidth) + Padding; }
        internal static float LabelLeft(float windowWidth) { return IconLeft(windowWidth) + IconSize + IconGap; }
        internal static float BarLeft(float windowWidth) { return LabelLeft(windowWidth) + LabelWidth + LabelGap; }
        internal static float ValueLeft(float windowWidth) { return BarLeft(windowWidth) + BarWidth + BarGap; }
    }

    internal struct HeaderMeterBounds
    {
        private const float LeftInset = 4f;
        private const float RightInset = 7f;
        private const float SparkleCapInset = 2f;
        private const float SparkleHeight = 5f;

        internal readonly Rect Track;
        internal readonly Rect Fill;
        internal readonly Rect SparkleClip;

        internal HeaderMeterBounds(Rect track, float fraction)
        {
            Track = track;
            float horizontalScale = track.Width / HeaderLayout.BarWidth;
            float innerLeft = track.TopLeft.x + LeftInset * horizontalScale;
            float innerRight = track.BottomRight.x - RightInset * horizontalScale;

            float clamped = fraction > 0f ? Math.Min(fraction, 1f) : 0f;
            float end = clamped == 1f ? innerRight : innerLeft + (innerRight - innerLeft) * clamped;
            Fill = new Rect(innerLeft, track.TopLeft.y, end, track.BottomRight.y);

            float inset = SparkleCapInset * horizontalScale;
            float height = SparkleHeight * track.Height / HeaderLayout.BarHeight;
            float y = track.TopLeft.y + (track.Height - height) * .5f;
            float left = Math.Min(Fill.BottomRight.x, innerLeft + inset);
            float right = Math.Max(left, Math.Min(Fill.BottomRight.x, innerRight - inset));
            SparkleClip = new Rect(left, y, right, y + height);
        }

        internal Rect FillArt
        {
            get
            {
                return NativeLayouts.Box(Track.TopLeft.x - Fill.TopLeft.x,
                    Track.TopLeft.y - Fill.TopLeft.y, Track.Width, Track.Height);
            }
        }
    }

    internal static class WindowGeometry
    {
        internal const float Width = 1386f;
        internal const float Height = 974f;
        internal const float ContentLeft = 24f;
        internal const float ContentTop = 144f;
        internal const float RightMargin = 32f;
        internal const float BottomMargin = 102f;
        internal const float ContentRight = Width - RightMargin;
        internal const float ContentBottom = Height - BottomMargin;
        internal const float ContentInset = 24f;
        internal const float ContentWidth = ContentRight - ContentLeft;
        internal const float ContentHeight = ContentBottom - ContentTop;
    }

    internal static class PowerLayout
    {
        internal const float TileSize = 84f;
        internal const float IconSize = 64f;
        internal const float IconTop = 4f;
        internal const float BandTop = IconTop + IconSize + 2f;
        internal const float BandHeight = 18f;
        internal const float CellHeight = BandTop + BandHeight + 2f;
        internal const float PitchX = 140f;
        internal const float PitchY = 114f;
        internal const float GridTop = 178f;
        internal const int ConnectionSlots = 64;

        internal const float RankMarker = 40f;
        internal const float StarSize = 22f;
        internal const float RankTrackWidth = 13f;
        internal const float PanelTop = WindowGeometry.ContentTop;
        internal const float PanelBottom = WindowGeometry.ContentBottom;
        internal const float PowersPanelLeft = WindowGeometry.ContentLeft;
        internal const float PowersPanelRight = WindowGeometry.ContentRight;

        internal const float CostIconSize = 16f;
        internal const float CostGap = 3f;
        internal const float CostDigitWidth = 8f;
        internal const float FooterIconSize = 22f;
        internal const float FooterLabelGap = 16f;
        internal const float FooterValueGap = 6f;
        internal const float PendingLeftGap = 44f;
        internal const float PendingWidth = 140f;
        internal const float CaptionWidth = 110f;
        internal const float CostGroupWidth = CostIconSize + CostGap + CostDigitWidth;

        internal const int NotchesPerRank = 2;
        internal const int NotchSlot = 16;
        internal const float NotchWidth = 10f;
        internal const float NotchHeight = 4f;

        internal const float CounterWidth = 38f;
        internal const float CounterHeight = 20f;

        internal const float FooterHeight = 44f;
        internal const float FooterTop = PanelBottom + 8f;
        internal const float HelpSize = 44f;
        internal const float HelpDiscSize = 31f;
        internal const float HelpOffsetX = 12f;
        internal const float HelpGlyphShiftX = 1f;
        internal const float HelpGlyphShiftY = 2.3f;
        internal const float HelpRaise = 6.5f;
        internal const float FooterIconRaise = 1.5f;
        internal const float HelpGap = 14f;
        internal const float PointsLeft = PowersPanelLeft;

        private const int TopRank = PerkProgression.RankCount - 1;

        internal const int Rows = PerkProgression.RankCount + 1;
        internal const int UltimateRow = 0;
        internal const float RankBarOffset = 90f;
        internal const float BranchPitch = 300f;
        internal const float LineWidth = 3f;
        internal const float TreeCenter = (WindowGeometry.ContentLeft + WindowGeometry.ContentRight + RankBarOffset + RankMarker / 2f) / 2f;
        internal const float LanesLeft = TreeCenter - (3f * PitchX + TileSize) / 2f;

        internal static float LaneX(float lane) { return (float)Math.Round(LanesLeft + lane * PitchX); }
        internal static float RowY(int row) { return GridTop + row * PitchY; }
        internal static int RankRow(int rank) { return Rows - 1 - rank; }
        internal static int RowOf(PerkSlot slot) { return slot.Ultimate ? UltimateRow : RankRow((int)slot.Rank); }
        internal static float RankY(int row) { return RowY(row) + (CellHeight - RankMarker) / 2f; }
        internal static float NotchTop(int rank, int notch)
        {
            float upperBottom = RankY(RankRow(rank + 1)) + RankMarker;
            float lowerTop = RankY(RankRow(rank));
            float gaps = (lowerTop - upperBottom) - NotchesPerRank * NotchHeight;
            float gap = gaps * notch / (NotchesPerRank + 1);
            return (float)Math.Floor(upperBottom + gap + 0.5f) + (notch - 1) * NotchHeight;
        }
        internal static float RankFillFraction(int rank, float progress)
        {
            if (rank >= TopRank)
            {
                return 1f;
            }
            if (rank < 0)
            {
                return 0f;
            }

            float lowerCenter = RankY(RankRow(rank)) + RankMarker / 2f;
            float first = lowerCenter - (NotchTop(rank, 2) + NotchHeight / 2f);
            float second = lowerCenter - (NotchTop(rank, 1) + NotchHeight / 2f);
            float thirds = Math.Max(0f, Math.Min(1f, progress)) * 3f;
            float height = thirds < 1f ? first * thirds
                : thirds < 2f ? first + (second - first) * (thirds - 1f)
                : second + (PitchY - second) * (thirds - 2f);
            return (rank * PitchY + height) / RankTrackHeight;
        }

        internal static float RankBarCenter(float leftmostPerk) { return leftmostPerk - RankBarOffset; }
        internal static float RankTrackHeight { get { return RowY(RankRow(0)) - RowY(RankRow(TopRank)); } }
        // Ultimate is a display row, never part of the five-rank proficiency track.
        internal static float RankTrackTop { get { return RowY(RankRow(TopRank)) + CellHeight / 2f; } }
    }
}

namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::Sims3.SimIFace;
    using global::Sims3.UI;

    internal static class JournalTheme
    {
        private static readonly Color ArrowEnabled = new Color(0xFFFFFFFF);
        private static readonly Color ArrowDisabled = new Color(0xFFAEB9CC);

        internal static void TintArrow(Button arrow, bool enabled)
        {
            Color shade = enabled ? ArrowEnabled : ArrowDisabled;
            if (arrow.ShadeColor.ARGB == shade.ARGB) return;
            arrow.ShadeColor = shade;
            arrow.Invalidate();
        }

        internal static void ApplyHud(Button book, Window glyph, Button familyTree, WindowBase panel)
        {
            try
            {
                CopyFace(Frame(book.Drawable), Frame(familyTree.Drawable));
                Window zodiac = NativeLayouts.Find<Window>(panel, NativeLayouts.Zodiac);
                if (zodiac != null && !zodiac.Disposed)
                {
                    Color shade = zodiac.ShadeColor;
                    if (shade.Alpha != 0 && shade.ARGB != 0xFF002D74 && shade.ARGB != 0xFFFFFFFF)
                    {
                        glyph.ShadeColor = shade;
                    }
                }
            }
            catch (ResetException)
            {
                throw;
            }
            catch (Exception error)
            {
                JournalBootstrap.ReportOnce("Reading the active UI skin for the HUD button", error);
            }
        }

        internal static JournalFrames ApplyDialog(Dialog journal)
        {
            JournalFrames frames = new JournalFrames(journal);
            UseDonor("HUDCollectionJournalDialog", 1, delegate(WindowBase donor)
            {
                frames.StyleCollection(donor);
                StyleClose(journal, donor);
            });
            frames.HasTwoButtonFace = StyleTwoButtonFrame(frames.TwoButtonFace);
            StyleCancel(journal);
            UseDonor("ThreeButtonDialog", 0x10000, delegate(WindowBase donor)
            {
                Text message = NativeLayouts.Find<Text>(donor, 1);
                if (message != null && message.TextColor.Alpha != 0)
                {
                    Color color = message.TextColor;
                    for (uint i = 0; ; i++)
                    {
                        WindowBase child = journal.GetChildByIndex(i);
                        if (child == null)
                        {
                            break;
                        }
                        Text label = child as Text;
                        if (label != null)
                        {
                            label.TextColor = color;
                        }
                    }
                }

                Button sample = NativeLayouts.Find<Button>(donor, 2);
                if (sample != null)
                {
                    StyleCounters(journal, Frame(sample.Drawable));
                }
            });
            for (uint i = 0; i < GrimoirePage.CategoryCount; i++)
            {
                Text caption = NativeLayouts.Find<Text>(journal, NativeLayouts.GrimoireFirstCaption + i);
                if (caption != null)
                {
                    caption.TextColor = new Color(0xFF0B246E);
                }
            }
            uint[] headerIds = {
                NativeLayouts.GrimoireListTitle,
                NativeLayouts.GrimoireTierHeader,
                NativeLayouts.GrimoireCostHeader,
                NativeLayouts.GrimoireTypeHeader,
                NativeLayouts.GrimoireIngredientsHeader,
                NativeLayouts.GrimoireDescriptionName,
                NativeLayouts.GrimoireDescriptionText
            };
            foreach (uint id in headerIds)
            {
                Text heading = NativeLayouts.Find<Text>(journal, id);
                if (heading != null)
                {
                    heading.TextColor = new Color(0xFF0B246E);
                }
            }
            Text empty = NativeLayouts.Find<Text>(journal, NativeLayouts.GrimoireEmptyList);
            if (empty != null) empty.TextColor = new Color(0xFF0B246E);
            uint[] mutedIds = { NativeLayouts.GrimoireDescriptionMeta, NativeLayouts.GrimoireDescriptionCost, NativeLayouts.GrimoireDescriptionPrompt, NativeLayouts.GrimoireDescriptionIngredients, NativeLayouts.GrimoireDescriptionDuration };
            foreach (uint id in mutedIds)
            {
                Text note = NativeLayouts.Find<Text>(journal, id);
                if (note != null) note.TextColor = new Color(0xFF5F78A3);
            }
            for (uint row = 0; row < GrimoirePage.VisibleRows; row++)
            {
                Text type = NativeLayouts.Find<Text>(journal, NativeLayouts.GrimoireFirstRowType + row);
                if (type != null) type.TextColor = new Color(0xFF0B246E);
                uint first = NativeLayouts.GrimoireFirstRow + row * 5;
                for (uint field = 2; field <= 4; field++)
                {
                    Text cell = NativeLayouts.Find<Text>(journal, first + field);
                    if (cell != null) cell.TextColor = new Color(0xFF0B246E);
                }
            }
            return frames;
        }

        internal static void ApplyTooltip(Window frame, Text title, Text tagline, Text body)
        {
            UseDonor("SimpleTextTooltip", 1, delegate(WindowBase donor)
            {
                StdDrawable source = DialogFrame(donor);
                StdDrawable target = Frame(frame.Drawable);
                if (source == null || target == null || source[DrawableBase.ControlStates.kNormal] == null)
                {
                    return;
                }

                CopyFace(target, source);
                frame.Invalidate();

                Text sample = donor as Text;
                if (sample != null)
                {
                    Color color = sample.TextColor;
                    if (color.Alpha != 0)
                    {
                        title.TextColor = color;
                        body.TextColor = color;
                    }
                    uint font = sample.TextStyle;
                    if (font != 0)
                    {
                        tagline.TextStyle = font;
                        body.TextStyle = font;
                    }
                }
            });
        }

        private static void StyleClose(Dialog journal, WindowBase donor)
        {
            Button sample = NativeLayouts.Find<Button>(donor, NativeLayouts.CollectionOkay);
            Button close = NativeLayouts.Find<Button>(journal, NativeLayouts.Close);
            if (sample == null || close == null)
            {
                return;
            }

            CopyFace(Frame(close.Drawable), Frame(sample.Drawable));
            if (sample.ShadeColor.Alpha != 0)
            {
                close.ShadeColor = sample.ShadeColor;
            }

            foreach (OccultTree tree in JournalPages.Trees)
            {
                Window help = NativeLayouts.Find<Window>(journal, tree.Id(PageControl.Page, (int)PageSlot.PointsHelpOuter));
                if (help != null && !help.Disposed)
                {
                    CopyFace(Frame(help.Drawable), Frame(close.Drawable));
                    help.ShadeColor = close.ShadeColor;
                    help.Invalidate();
                }
            }
        }

        private static readonly ulong[] TwoButtonLayouts =
        {
            0x54D0A9831E5754E7UL,
            0xB73E807A1250DC6FUL,
            0xBD8616686C83937BUL
        };
        private static readonly int[] TwoButtonExports = { 1, 1, 0x10000 };

        private static bool StyleTwoButtonFrame(Window footer)
        {
            StdDrawable target = Frame(footer.Drawable);
            if (target == null)
            {
                return false;
            }

            for (int i = 0; i < TwoButtonLayouts.Length; i++)
            {
                Layout layout = null;
                try
                {
                    layout = UIManager.LoadLayout(new ResourceKey(TwoButtonLayouts[i], 0x025C95B6, 0));
                    if (!NativeUi.HasLayout(layout))
                    {
                        continue;
                    }
                    WindowBase donor = layout.GetWindowByExportID(TwoButtonExports[i]);
                    if (donor == null || donor.Disposed)
                    {
                        continue;
                    }
                    StdDrawable source = DialogFrame(donor);
                    if (source == null || source[DrawableBase.ControlStates.kNormal] == null)
                    {
                        continue;
                    }

                    CopyFace(target, source);
                    footer.ShadeColor = donor.ShadeColor;
                    footer.Invalidate();
                    return true;
                }
                catch (ResetException)
                {
                    throw;
                }
                catch (Exception error)
                {
                    JournalBootstrap.ReportOnce("Loading a two-button frame donor", error);
                }
                finally
                {
                    NativeLayouts.Release(layout, false);
                }
            }
            return false;
        }

        private static void StyleCancel(Dialog journal)
        {
            Button checkmark = NativeLayouts.Find<Button>(journal, NativeLayouts.Close);
            Button cancel = NativeLayouts.Find<Button>(journal, NativeLayouts.Cancel);
            if (checkmark == null || cancel == null)
            {
                return;
            }

            CopyFace(Frame(cancel.Drawable), Frame(checkmark.Drawable));
            cancel.ShadeColor = checkmark.ShadeColor;
            cancel.Invalidate();
        }

        // Settings choices inherit the same live, skin-resolved faces as the
        // journal footer. Never leave the private layout's fallback blue faces.
        internal static void StyleSettingsChoice(Button target, Button donor)
        {
            if (target == null || donor == null) return;
            StdDrawable targetFace = Frame(target.Drawable), sourceFace = Frame(donor.Drawable);
            CopyFace(targetFace, sourceFace);
            if (targetFace != null && sourceFace != null)
            {
                UIImage normal = sourceFace[DrawableBase.ControlStates.kNormal];
                if (normal != null)
                    for (int i = 0; i < 8; i++)
                    {
                        DrawableBase.ControlStates state = (DrawableBase.ControlStates)i;
                        targetFace[state] = sourceFace[state] ?? normal;
                    }
                targetFace.HitMask = sourceFace.HitMask;
                targetFace.BevelWidth = sourceFace.BevelWidth;
                targetFace.GlowType = sourceFace.GlowType;
                targetFace.GlowMask = sourceFace.GlowMask;
                targetFace.GlowScale = sourceFace.GlowScale;
                targetFace.GlowColor = sourceFace.GlowColor;
            }
            if ((donor.ShadeColor.ARGB >> 24) != 0) target.ShadeColor = donor.ShadeColor;
            target.Invalidate();
        }

        internal static void StyleSettingsTogglePair(Button enabled, Button disabled)
        {
            UseDonor("HUDCollectionJournalDialog", 1, delegate(WindowBase dialog)
            {
                Button sample = NativeLayouts.Find<Button>(dialog, NativeLayouts.CollectionOkay);
                StyleSettingsChoice(enabled, sample);
                StyleSettingsChoice(disabled, sample);
            });
        }

        internal static void StyleSettingsReset(Button target)
        {
            UseDonor("ThreeButtonDialog", 0x10000, delegate(WindowBase dialog)
            {
                StyleSettingsChoice(target, NativeLayouts.Find<Button>(dialog, 2));
            });
        }

        private static void StyleCounters(Dialog journal, StdDrawable face)
        {
            foreach (OccultTree tree in JournalPages.Trees)
            {
                for (int i = 0; i < tree.Perks.Length; i++)
                {
                    StyleFace(NativeLayouts.Find<Window>(journal, tree.Id(PageControl.CounterPlate, i)), face);
                }
            }
        }

        private static void StyleFace(Window target, StdDrawable face)
        {
            if (target != null)
            {
                CopyFace(Frame(target.Drawable), face);
                target.Invalidate();
            }
        }

        private static void UseDonor(string name, int export, Action<WindowBase> apply)
        {
            try
            {
                Layout layout = UIManager.LoadLayout(NativeLayouts.Key(name));
                try
                {
                    if (NativeUi.HasLayout(layout))
                    {
                        WindowBase donor = layout.GetWindowByExportID(export);
                        if (donor != null && !donor.Disposed)
                        {
                            apply(donor);
                        }
                    }
                }
                finally
                {
                    NativeLayouts.Release(layout, false);
                }
            }
            catch (ResetException)
            {
                throw;
            }
            catch (Exception error)
            {
                JournalBootstrap.ReportOnce("Loading native donor layout " + name, error);
            }
        }

        internal static StdDrawable DialogFrame(WindowBase dialog)
        {
            return Frame(NativeUi.DialogDrawable(dialog));
        }

        internal static StdDrawable Frame(DrawableBase drawable)
        {
            MultiDrawable layers = drawable as MultiDrawable;
            return layers == null ? drawable as StdDrawable : layers[0] as StdDrawable;
        }

        internal static void CopyFace(StdDrawable target, StdDrawable source)
        {
            if (CopyImages(target, source))
            {
                target.ScaleType = source.ScaleType;
                target.ScaleAmount = source.ScaleAmount;
                target.ScaleArea = source.ScaleArea;
            }
        }

        private static bool CopyImages(StdDrawable target, StdDrawable source)
        {
            if (source == null || target == null || source[DrawableBase.ControlStates.kNormal] == null)
            {
                return false;
            }

            for (int i = 0; i < 8; i++)
            {
                DrawableBase.ControlStates state = (DrawableBase.ControlStates)i;
                UIImage image = source[state];
                if (image != null)
                {
                    target[state] = image;
                }
            }
            return true;
        }
    }

    internal sealed class TabFaces
    {
        private static readonly DrawableBase.ControlStates[] Replaced =
        {
            DrawableBase.ControlStates.kNormal,
            DrawableBase.ControlStates.kHighlighted,
            DrawableBase.ControlStates.kCheckedNormal,
            DrawableBase.ControlStates.kCheckedHighlighted,
            DrawableBase.ControlStates.kCheckedActive
        };

        private readonly Button[] buttons;
        private readonly UIImage[][] original;
        private readonly UIImage[] pressed;

        internal TabFaces(Button[] buttons)
        {
            this.buttons = buttons;
            original = new UIImage[buttons.Length][];
            pressed = new UIImage[buttons.Length];
            for (int i = 0; i < buttons.Length; i++)
            {
                StdDrawable face = JournalTheme.Frame(buttons[i].Drawable);
                if (face == null)
                {
                    continue;
                }

                original[i] = new UIImage[Replaced.Length];
                for (int s = 0; s < Replaced.Length; s++)
                {
                    original[i][s] = face[Replaced[s]];
                }
                pressed[i] = face[DrawableBase.ControlStates.kActive];
            }
        }

        internal void Show(int active)
        {
            for (int i = 0; i < buttons.Length; i++)
            {
                StdDrawable face = JournalTheme.Frame(buttons[i].Drawable);
                if (face == null || original[i] == null || original[i][0] == null || pressed[i] == null)
                {
                    continue;
                }

                for (int s = 0; s < Replaced.Length; s++)
                {
                    UIImage keep = original[i][s] ?? original[i][0];
                    face[Replaced[s]] = i == active ? pressed[i] : keep;
                }
                buttons[i].Invalidate();
            }
        }
    }

    internal sealed class JournalFrames
    {
        private const float FooterWidth = 144f;
        private const float FooterHeight = 86f;

        private readonly Dialog journal;
        private readonly Window upper;
        private readonly Window lowerLeft;
        private readonly Window footer;
        private readonly Window upperFace;
        private readonly Window lowerLeftFace;
        private readonly Window singleButtonFace;
        internal readonly Window TwoButtonFace;
        internal bool HasTwoButtonFace;

        internal JournalFrames(Dialog journal)
        {
            this.journal = journal;
            upper = Clip(NativeLayouts.FrameUpper);
            lowerLeft = Clip(NativeLayouts.FrameLowerLeft);
            footer = Clip(NativeLayouts.FrameFooter);
            upperFace = Face(upper, NativeLayouts.FrameUpper + 1);
            lowerLeftFace = Face(lowerLeft, NativeLayouts.FrameLowerLeft + 1);
            singleButtonFace = Face(footer, NativeLayouts.FrameFooter + 1);
            TwoButtonFace = Face(footer, NativeLayouts.FrameFooter + 2);
        }

        private Window Clip(uint id)
        {
            Window clip = NativeLayouts.Require<Window>(journal, id);
            clip.Clip = true;
            clip.IgnoreMouse = true;
            return clip;
        }

        private static Window Face(Window clip, uint id)
        {
            Window face = NativeLayouts.Require<Window>(clip, id);
            face.IgnoreMouse = true;
            return face;
        }

        internal void StyleCollection(WindowBase donor)
        {
            StdDrawable face = JournalTheme.DialogFrame(donor);
            Apply(upperFace, face, donor.ShadeColor);
            Apply(lowerLeftFace, face, donor.ShadeColor);
            Apply(singleButtonFace, face, donor.ShadeColor);
        }

        private static void Apply(Window target, StdDrawable face, Color shade)
        {
            JournalTheme.CopyFace(JournalTheme.Frame(target.Drawable), face);
            target.ShadeColor = shade;
            target.Invalidate();
        }

        internal void Layout(float scale)
        {
            float width = journal.Area.Width;
            float height = journal.Area.Height;
            float x = width - (float)Math.Round(FooterWidth * scale);
            float y = height - (float)Math.Round(FooterHeight * scale);
            upper.Area = new Rect(0f, 0f, width, y);
            lowerLeft.Area = new Rect(0f, y, x, height);
            footer.Area = new Rect(x, y, width, height);
            upperFace.Area = NativeLayouts.Box(0f, 0f, width, height);
            lowerLeftFace.Area = NativeLayouts.Box(0f, -y, width, height);
            singleButtonFace.Area = NativeLayouts.Box(-x, -y, width, height);
            TwoButtonFace.Area = singleButtonFace.Area;
        }

        internal void Show(bool wantTwoNotch)
        {
            bool twoButtons = wantTwoNotch && HasTwoButtonFace;
            singleButtonFace.Visible = !twoButtons;
            TwoButtonFace.Visible = twoButtons;
        }
    }
}
