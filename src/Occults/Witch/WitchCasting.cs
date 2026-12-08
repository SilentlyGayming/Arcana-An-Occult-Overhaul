namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Reflection;
    using global::Sims3.Gameplay.ActorSystems;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.Gameplay.Interactions;
    using global::Sims3.Gameplay.Objects.Alchemy;
    using global::Sims3.SimIFace;
    using global::Sims3.UI.Hud;

    internal sealed class TargetSpell
    {
        private const BindingFlags Methods = BindingFlags.Instance | BindingFlags.NonPublic;

        internal readonly InteractionDefinition Stock;
        internal readonly SpellEntry CatalogEntry;
        internal readonly MagicSpell Category;
        internal readonly MagicWand.SpellType Id;
        internal readonly BuffNames Backfire;
        internal readonly BuffNames TimedCurse;
        internal readonly float BaseCost;
        internal readonly MethodInfo NativeSuccess;
        internal readonly MethodInfo NativeFailure;
        internal readonly MethodInfo NativeEpicAllowed;
        internal readonly MethodInfo NativePreparation;
        internal readonly MethodInfo NativeSuccessVisual;
        internal readonly string JazzState;
        internal readonly MethodInfo SuccessVfx;
        internal readonly MethodInfo EpicVfx;
        internal readonly MethodInfo HitVfx;

        internal TargetSpell(string id, InteractionDefinition stock, MagicWand.CastSpell template, BuffNames backfire)
            : this(id, stock, template, backfire, BuffNames.Undefined)
        {
        }

        internal TargetSpell(string id, InteractionDefinition stock, MagicWand.CastSpell template,
            BuffNames backfire, BuffNames timedCurse)
        {
            SpellEntry entry = SpellCatalog.Find(id);
            if (entry == null) throw new InvalidOperationException("Missing spell catalog entry: " + id);
            Stock = stock;
            CatalogEntry = entry;
            Category = MagicSpell.For(entry);
            BaseCost = entry.Cost;
            Type type = template.GetType();
            Backfire = backfire;
            TimedCurse = timedCurse;
            NativeSuccessVisual = type.GetMethod("ShowSuccessVfx", Methods);
            NativeSuccess = type.GetMethod("OnSpellSuccess", Methods);
            NativeFailure = type.GetMethod("OnSpellEpicFailure", Methods);
            NativeEpicAllowed = type.GetMethod("EpicFailureAllowed", Methods);
            NativePreparation = type.GetMethod("AdditionalInteractionPreparation", Methods);
            Id = (MagicWand.SpellType)Read(type, "TypeOfSpell", template);
            JazzState = (string)Read(type, "JazzStateName", template);
            SuccessVfx = type.GetProperty("SuccessVfxName", Methods).GetGetMethod(true);
            EpicVfx = type.GetProperty("EpicFailVfxName", Methods).GetGetMethod(true);
            HitVfx = type.GetProperty("HitVfxName", Methods).GetGetMethod(true);
        }

        private static object Read(Type type, string property, MagicWand.CastSpell template)
        {
            return WitchSimCast.Invoke(type.GetProperty(property, Methods).GetGetMethod(true), template, null);
        }

        public abstract class Definition : InteractionDefinition<Sim, Sim, WitchSimCast>, IHasTraitIcon, IHasMenuPathIcon, IOverridesVisualType
        {
            internal abstract TargetSpell Spell { get; }

            protected override InteractionInstance CreateInstance(ref InteractionInstanceParameters parameters)
            {
                if (!MagicCasters.IsCaster(parameters.Actor as Sim))
                {
                    InteractionInstanceParameters original = parameters.CloneForNewInteraction(Spell.Stock);
                    return Spell.Stock.CreateInstanceFromParameters(ref original);
                }
                return base.CreateInstance(ref parameters);
            }

            public override string GetInteractionName(ref InteractionInstanceParameters parameters)
            {
                InteractionInstanceParameters original = parameters.CloneForNewInteraction(Spell.Stock);
                return Spell.Stock.GetInteractionName(ref original);
            }

            public override string[] GetPath(bool female)
            {
                return Spell.Stock.GetPath(female);
            }

            public InteractionVisualTypes GetVisualType
            {
                get { IOverridesVisualType provider = Spell.Stock as IOverridesVisualType; return provider == null ? InteractionVisualTypes.Standard : provider.GetVisualType; }
            }

            public ResourceKey GetTraitIcon(Sim sim, Sims3.Gameplay.Abstracts.GameObject target)
            {
                return OccultActionIcons.For(sim);
            }

            public ResourceKey GetPathIcon(Sim sim, Sims3.Gameplay.Abstracts.GameObject target)
            {
                return OccultActionIcons.For(sim);
            }

            protected override bool Test(Sim actor, Sim target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            {
                if (MagicCasters.IsInnateCaster(actor))
                {
                    return InnateSpellTests.Allows(Spell, actor, target, ref tooltip);
                }
                InteractionInstanceParameters parameters = new InteractionInstanceParameters(new InteractionObjectPair(Spell.Stock, target),
                    actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), autonomous, true);
                if (actor.OccultManager == null || MagicWand.HasWand(actor) || !CastingContext.HasPracticallyMagic(actor))
                {
                    return SpellKnowledgeGates.TestNative(Spell.Stock, ref parameters, ref tooltip) == InteractionTestResult.Pass;
                }

                OccultWitch witch = actor.OccultManager.GetOccultType(OccultTypes.Witch) as OccultWitch;
                bool casting = witch.IsCastingSpell;
                try
                {
                    witch.IsCastingSpell = true;
                    return SpellKnowledgeGates.TestNative(Spell.Stock, ref parameters, ref tooltip) == InteractionTestResult.Pass;
                }
                finally
                {
                    witch.IsCastingSpell = casting;
                }
            }
        }

        public sealed class GoodLuckCharm : Definition
        {
            private static readonly TargetSpell value = new TargetSpell("good_luck", MagicWand.CastGoodLuckCharm.Singleton,
                new MagicWand.CastGoodLuckCharm(), BuffNames.FeelingUnlucky);

            internal override TargetSpell Spell { get { return value; } }
        }

        public sealed class LoveCharm : Definition
        {
            private static readonly TargetSpell value = new TargetSpell("love", MagicWand.CastLoveCharm.Singleton,
                new MagicWand.CastLoveCharm(), BuffNames.Undefined);

            internal override TargetSpell Spell { get { return value; } }
        }

        public sealed class SunlightCharm : Definition
        {
            private static readonly TargetSpell value = new TargetSpell("sunlight", MagicWand.CastSunlightCharm.Singleton,
                new MagicWand.CastSunlightCharm(), BuffNames.Dazed);

            internal override TargetSpell Spell { get { return value; } }
        }

        public sealed class PestilenceCurse : Definition
        {
            private static readonly TargetSpell value = new TargetSpell("pestilence", MagicWand.CastPestilenceCurse.Singleton,
                new MagicWand.CastPestilenceCurse(), BuffNames.SickAndTired, BuffNames.SickAndTired);

            internal override TargetSpell Spell { get { return value; } }
        }

        public sealed class IceBlast : Definition
        {
            private static readonly TargetSpell value = new TargetSpell("ice_blast", MagicWand.CastIceBlast.Singleton,
                new MagicWand.CastIceBlast(), BuffNames.SoCold);

            internal override TargetSpell Spell { get { return value; } }
        }

        public sealed class HauntingCurse : Definition
        {
            private static readonly TargetSpell value = new TargetSpell("haunting", MagicWand.CastHauntingCurse.Singleton,
                new MagicWand.CastHauntingCurse(), BuffNames.Undefined, BuffNames.Haunted);

            internal override TargetSpell Spell { get { return value; } }
        }

        public sealed class FireBlast : Definition
        {
            private static readonly TargetSpell value = new TargetSpell("fire_blast", MagicWand.CastFireBlast.Singleton,
                new MagicWand.CastFireBlast(), BuffNames.Undefined);

            internal override TargetSpell Spell { get { return value; } }
        }

        public sealed class Toadify : Definition
        {
            private static readonly TargetSpell value = new TargetSpell("toadification", MagicWand.CastToadify.Singleton,
                new MagicWand.CastToadify(), BuffNames.Undefined);

            internal override TargetSpell Spell { get { return value; } }
        }

        public sealed class MotiveSpell : Definition
        {
            private readonly TargetSpell value;

            internal MotiveSpell(TargetSpell spell)
            {
                value = spell;
            }

            internal override TargetSpell Spell { get { return value; } }

            internal static MotiveSpell Create(SpellEntry entry, CommodityKind motive, int level)
            {
                bool charm = entry.Category == SpellCategory.Charm;
                Type definition = charm ? typeof(MagicWand.CastMotiveCharm.Definition) : typeof(MagicWand.CastMotiveCurse.Definition);
                InteractionDefinition stock = (InteractionDefinition)Activator.CreateInstance(definition,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new object[] { motive, level }, null);
                MagicWand.CastSpell template = charm ? (MagicWand.CastSpell)new MagicWand.CastMotiveCharm() : new MagicWand.CastMotiveCurse();
                return new MotiveSpell(new TargetSpell(entry.Id, stock, template, BuffNames.Undefined));
            }
        }
    }
}

namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Collections.Generic;
    using global::System.Reflection;
    using global::Sims3.Gameplay.ActorSystems;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.Gameplay.Core;
    using global::Sims3.Gameplay.EventSystem;
    using global::Sims3.Gameplay.Interactions;
    using global::Sims3.Gameplay.Objects.Alchemy;
    using global::Sims3.Gameplay.Skills;
    using global::Sims3.Gameplay.Utilities;
    using global::Sims3.Gameplay;
    using global::Sims3.SimIFace;

    public sealed class WitchSimCast : MagicWand.CastSpell
    {
        public override ThumbnailKey GetIconKey() { return OccultActionIcons.Thumbnail(Actor); }
        private const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly FieldInfo NativeJig = typeof(MagicWand.CastSpell).GetField("mJig", InstanceFields);
        private static readonly FieldInfo NativeWand = typeof(MagicWand.CastSpell).GetField("mWand", InstanceFields);
        private static readonly FieldInfo NativeSucceeded = typeof(MagicWand.CastSpell).GetField("mSpellCastingSucceeded", InstanceFields);
        private static readonly FieldInfo SpellEffect = typeof(MagicWand.CastSpell).GetField("mSpellEffect", InstanceFields);
        private static readonly FieldInfo HitEffect = typeof(MagicWand.CastSpell).GetField("mHitEffect", InstanceFields);
        private static readonly FieldInfo NativeEpic = typeof(MagicWand.CastSpell).GetField("mSpellCastingEpiclyFailed", InstanceFields);
        private static readonly Type TargetInteractionType = typeof(MagicWand).GetNestedType("BeTargetOfSpell", BindingFlags.NonPublic);
        private static readonly PropertyInfo TargetCaster = TargetInteractionType.GetProperty("Caster");
        private static readonly PropertyInfo TargetJig = TargetInteractionType.GetProperty("Jig");
        private static readonly FieldInfo TargetSingleton = TargetInteractionType.GetField("Singleton");
        private static readonly FieldInfo CloseRange = typeof(MagicWand.CastSpell).GetField("kCloseEnoughToPlaceJig", BindingFlags.Static | BindingFlags.NonPublic);
        private static readonly FieldInfo StepAwayRange = typeof(MagicWand.CastSpell).GetField("kDistanceToForceRouteAway", BindingFlags.Static | BindingFlags.NonPublic);

        [Persistable(false)]
        private MagicWand.CastSpell native;
        [Persistable(false)]
        private TargetSpell spell;
        [Persistable(false)]
        private CastingRules rules;
        private float emotions;
        private float spent;
        private bool fizzlePenalty;
        private MagicHands temporaryHands;

        internal MagicWand ActiveWand { get { return mWand; } }

        protected override MagicWand.SpellType TypeOfSpell
        {
            get { return ((TargetSpell.Definition)InteractionDefinition).Spell.Id; }
        }
        protected override string JazzStateName { get { return spell.JazzState; } }
        protected override string SuccessVfxName { get { return (string)Invoke(spell.SuccessVfx, native, null); } }
        protected override string EpicFailVfxName { get { return (string)Invoke(spell.EpicVfx, native, null); } }
        protected override string HitVfxName { get { return (string)Invoke(spell.HitVfx, native, null); } }

        protected override bool Run()
        {
            TargetSpell.Definition definition = (TargetSpell.Definition)InteractionDefinition;
            spell = definition.Spell;
            if (!SpellKnowledge.Knows(Actor, SpellKnowledgeGates.EntryFor(spell.Stock))) return false;
            native = (MagicWand.CastSpell)spell.Stock.CreateInstance(Target, Actor, GetPriority(), Autonomous, CancellableByPlayer);

            long start = SimClock.CurrentTicks;
            CasterKind kind;
            if (!MagicCasters.TryKind(Actor, out kind) || Actor.SkillManager == null) return false;
            SkillNames skillName = MagicCasters.SkillFor(kind);
            Actor.SkillManager.AddElement(skillName);
            Skill skill = Actor.SkillManager.GetElement(skillName);
            MagicCasters.EnsureHands(Actor);
            mWand = CastingContext.EquippedWand(Actor);
            if (skill == null)
            {
                return false;
            }
            if (mWand == null && MagicCasters.NeedsHands(Actor))
            {
                var hands = GlobalFunctions.CreateObjectOutOfWorld("magicHandsLHR", ProductVersion.EP7);
                temporaryHands = hands as MagicHands;
                if (temporaryHands == null && hands != null)
                {
                    hands.Destroy();
                }
                if (temporaryHands != null) MagicCasters.MakeWorthless(temporaryHands);
                mWand = temporaryHands;
            }
            if (mWand == null)
            {
                return false;
            }

            mWand.PrepareForUse(Actor);
            if (!RouteForCast(start))
            {
                return false;
            }
            if (!ResolveCast())
            {
                return false;
            }

            StandardEntry();
            bool updating = false;
            bool completed = false;
            try
            {
                BeginCommodityUpdates();
                updating = true;
                AnimateCast(skill);
                DrainMotives();
                if (Actor.Motives.GetValue(CommodityKind.Hunger) <= Actor.Motives.GetMin(CommodityKind.Hunger))
                {
                    EventTracker.SendEvent(EventTypeId.kDiedFromCastingSpell, Actor);
                }
                if (mSpellCastingSucceeded)
                {
                    AnimateSim("Success");
                    OnSpellSuccess();
                    if (fizzlePenalty) MagicRecovery.Fizzle(Actor, rules);
                    completed = true;
                }
                else
                {
                    if (fizzlePenalty) MagicRecovery.Fizzle(Actor, rules);
                    AnimateSim(mSpellCastingEpiclyFailed ? "Epic" : "Fail");
                    if (mSpellCastingEpiclyFailed)
                    {
                        OnSpellEpicFailure();
                    }
                }
                EventTracker.SendEvent(EventTypeId.kCastSpell, Actor);
                return completed;
            }
            finally
            {
                try
                {
                    if (updating)
                    {
                        EndCommodityUpdates(completed);
                    }
                }
                finally
                {
                    StandardExit();
                }
            }
        }

        public override void Cleanup()
        {
            try
            {
                base.Cleanup();
            }
            finally
            {
                if (temporaryHands != null)
                {
                    if (Actor != null && Actor.Inventory != null) Actor.Inventory.TryToRemove(temporaryHands);
                    temporaryHands.Destroy();
                    temporaryHands = null;
                }
            }
        }

        private bool RouteForCast(long start)
        {
            bool solo = Actor == Target;
            InteractionInstance follower = null;
            float close = (float)CloseRange.GetValue(null);
            if (!solo)
            {
                if (Actor.HasExitReason())
                {
                    return false;
                }
                InteractionDefinition targetDefinition = (InteractionDefinition)TargetSingleton.GetValue(null);
                follower = targetDefinition.CreateInstance(Actor, Target, GetPriority(), false, false);
                follower.LinkedInteractionInstance = this;
                TargetCaster.SetValue(follower, Actor, null);
                if (!Target.InteractionQueue.AddNext(follower))
                {
                    return false;
                }
                if (Actor.GetDistanceToObjectSquared(Target) > close * close && !Actor.RouteToPointRadius(Target.Position, close))
                {
                    return false;
                }
            }

            SocialJig jig = GlobalFunctions.CreateObjectOutOfWorld(solo ? "practiceSpell_jig" : "castSpell_jig", ProductVersion.EP7) as SocialJig;
            if (jig == null)
            {
                return false;
            }
            NativeJig.SetValue(this, jig);
            jig.RegisterParticipants(Actor, solo ? null : Target);
            jig.SetOpacity(0f, 0f);
            Vector3 position = Actor.Position;
            Vector3 forward = Actor.ForwardVector;
            if (!GlobalFunctions.FindGoodLocationNearby(jig, ref position, ref forward))
            {
                return false;
            }
            jig.SetPosition(position);
            jig.SetForward(forward);
            jig.AddToWorld();

            if (follower != null)
            {
                TargetJig.SetValue(follower, jig, null);
                float stepAway = (float)StepAwayRange.GetValue(null);
                while (!jig.RouteComplete && !Actor.HasExitReason(ExitReason.Default))
                {
                    if (SimClock.ConvertFromTicks(SimClock.CurrentTicks - start, TimeUnit.Minutes) > 15f &&
                        Actor.GetDistanceToObject(jig) < stepAway)
                    {
                        Actor.RouteToObjectRadialRange(jig, stepAway, stepAway);
                    }
                    Simulator.Sleep(0);
                }
            }
            return Actor.DoRoute(jig.RouteToJigA(Actor));
        }

        private bool ResolveCast()
        {
            rules = MagicCasters.ReadRules(Actor);
            float needPenalty;
            int empty;
            CastingContext.CountNeeds(Actor, out needPenalty, out empty, null);
            emotions = CastingContext.EmotionPenalty(Actor);
            float accuracy = rules.Accuracy(spell.Category, rules.Innate ? rules.InnateAccuracy : CastingContext.WandBonus(mWand, false),
                emotions, needPenalty, empty);
            mSpellCastingSucceeded = RandomUtil.RandomChance(accuracy);
            fizzlePenalty = MagicCasters.ResolveBacklash(Actor, rules, spell.Category, accuracy, false, ref mSpellCastingSucceeded);
            // Occultist's Bane makes spells fail on its lot; Hex-Proof turns aside curses and blasts.
            if (mSpellCastingSucceeded && (MagicSuppression.Blocks(Actor, Target) || ((spell.Category.IsCurse
                || spell.Id == MagicWand.SpellType.FireBlast || spell.Id == MagicWand.SpellType.IceBlast) && EnchantmentEffects.Resists(Target))))
                mSpellCastingSucceeded = false;
            NativeWand.SetValue(native, mWand);
            NativeSucceeded.SetValue(native, mSpellCastingSucceeded);
            mSpellCastingEpiclyFailed = !mSpellCastingSucceeded &&
                (bool)Invoke(spell.NativeEpicAllowed, native, null) && RandomUtil.RandomChance(mWand.EpicFailChance(Actor));
            NativeEpic.SetValue(native, mSpellCastingEpiclyFailed);
            return (bool)Invoke(spell.NativePreparation, native, null);
        }

        private void AnimateCast(Skill skill)
        {
            EnterStateMachine(Actor == Target ? "SpellcastingSolo" : "SpellcastingSocial", "Enter", "x");
            if (Actor != Target)
            {
                SetActor("y", Target);
            }
            SetParameter("noWand", mWand is MagicHands);
            SetActor("wand", mWand);
            SetParameter("isSkilled", skill.SkillLevel >= MagicWand.kExpertLevel);
            AddOneShotScriptEventHandler(101, ShowSuccessVfx);
            AddOneShotScriptEventHandler(102, ShowFailVfx);
            AddOneShotScriptEventHandler(103, ShowEpicFailVfx);
            AnimateSim(JazzStateName);
        }

        protected override void ShowSuccessVfx(StateMachineClient sender, IEvent evt)
        {
            if (spell.NativeSuccessVisual.DeclaringType == typeof(MagicWand.CastSpell))
            {
                base.ShowSuccessVfx(sender, evt);
                return;
            }

            try
            {
                Invoke(spell.NativeSuccessVisual, native, new object[] { sender, evt });
            }
            finally
            {
                SpellEffect.SetValue(this, SpellEffect.GetValue(native));
                HitEffect.SetValue(this, HitEffect.GetValue(native));
                SpellEffect.SetValue(native, null);
                HitEffect.SetValue(native, null);
            }
        }

        protected override void DrainMotives()
        {
            if (rules.Innate)
            {
                spent = MagicCasters.SpendInnate(Actor, rules, rules.FinalCost(spell.BaseCost, spell.Category, 1f));
                return;
            }
            float before = Actor.Motives.GetValue(CommodityKind.MagicFatigue);
            float logicalCost = rules.FinalCost(spell.BaseCost, spell.Category, 1f);
            float drain = rules.FatigueDrain(logicalCost, Actor.Motives.GetMin(CommodityKind.MagicFatigue),
                Actor.Motives.GetMax(CommodityKind.MagicFatigue));
            mWand.DrainMotive(Actor, CommodityKind.MagicFatigue, -drain);
            spent = Math.Max(0f, Actor.Motives.GetValue(CommodityKind.MagicFatigue) - before);
        }

        protected override void OnSpellSuccess()
        {
            if (GenieBlessings.Resists(Actor, Target, spell.CatalogEntry)) return;
            object shield = GenieBlessings.ShieldSpell(Actor, Target, spell.CatalogEntry);
            BuffInstance prior = rules.Hexweaver && spell.TimedCurse != BuffNames.Undefined
                ? Target.BuffManager.GetElement(spell.TimedCurse) : null;
            float before = prior == null ? 0f : prior.TimeoutCount;
            Invoke(spell.NativeSuccess, native, null);
            if (rules.Hexweaver && spell.TimedCurse != BuffNames.Undefined)
            {
                BuffInstance applied = Target.BuffManager.GetElement(spell.TimedCurse);
                if (applied != null && applied.TimeoutCount > 0f && (applied != prior || applied.TimeoutCount > before))
                {
                    applied.TimeoutCount *= CastingRules.HexweaverDuration;
                }
            }
            GenieBlessings.ShortenSpell(shield, Target);
            if (rules.DarkArts && emotions > 0f && spent > 0f && RandomUtil.RandomChance(CastingRules.DarkArtsRefundChance))
            {
                Actor.Motives.ChangeValue(CommodityKind.MagicFatigue, -spent * rules.RefundFraction(spell.Category));
            }
        }

        protected override void OnSpellEpicFailure()
        {
            if (!WitchBackfires.TryIntercept(Actor, spell, rules))
            {
                Invoke(spell.NativeFailure, native, null);
            }
        }

        internal static object Invoke(MethodInfo method, object instance, object[] args)
        {
            try
            {
                return method.Invoke(instance, args);
            }
            catch (TargetInvocationException error)
            {
                throw error.InnerException ?? error;
            }
        }
    }

    internal static class WitchBackfires
    {
        internal static bool TryIntercept(Sim caster, TargetSpell spell, CastingRules rules)
        {
            BuffInstance template;
            if (spell.Backfire == BuffNames.Undefined || !BuffManager.BuffDictionary.TryGetValue((ulong)spell.Backfire, out template) ||
                !Accepts(caster, template))
            {
                return false;
            }

            if (rules.Familiar && RandomUtil.RandomChance(CastingRules.FamiliarProtection))
            {
                return true;
            }
            if (rules.ScapegoatChance == 0f || caster.LotCurrent == null)
            {
                return false;
            }

            List<Sim> eligible = new List<Sim>();
            foreach (Sim sim in caster.LotCurrent.GetSims())
            {
                if (CastingContext.Nearby(caster, sim) && Accepts(sim, template) &&
                    !sim.BuffManager.HasElement(spell.Backfire))
                {
                    eligible.Add(sim);
                }
            }
            if (eligible.Count == 0 || !RandomUtil.RandomChance(rules.ScapegoatChance))
            {
                return false;
            }

            eligible.Sort(delegate(Sim a, Sim b)
            {
                return caster.GetDistanceToObjectSquared(a).CompareTo(caster.GetDistanceToObjectSquared(b));
            });
            foreach (Sim sim in eligible)
            {
                if (sim.BuffManager.AddElement(spell.Backfire, Origin.FromSpell))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool Accepts(Sim sim, BuffInstance template)
        {
            return sim.SimDescription.IsHuman && sim.SimDescription.TeenOrAbove &&
                !sim.SimDescription.IsDead && !sim.SimDescription.IsGhost &&
                sim.BuffManager != null && (sim.SimDescription.GetCASAGSAvailabilityFlags() & template.mBuff.AvailabilityFlags) != 0 &&
                template.mBuff.ShouldAdd(sim.BuffManager, MoodAxis.None, template.EffectValue);
        }
    }
}
