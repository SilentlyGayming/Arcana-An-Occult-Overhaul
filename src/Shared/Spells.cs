namespace Arcana
{
    using global::System;
    using global::System.Collections.Generic;
    using global::System.Globalization;
    using global::System.Reflection;
    using global::Sims3.Gameplay.Abstracts;
    using global::Sims3.Gameplay.ActorSystems;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.Gameplay.CAS;
    using global::Sims3.Gameplay.Controllers;
    using global::Sims3.Gameplay.Core;
    using global::Sims3.Gameplay.Interactions;
    using global::Sims3.Gameplay.Interfaces;
    using global::Sims3.Gameplay.Objects.Alchemy;
    using global::Sims3.Gameplay.Services;
    using global::Sims3.Gameplay.Skills;
    using global::Sims3.Gameplay.Socializing;
    using global::Sims3.Gameplay.Utilities;
    using global::Sims3.SimIFace;
    using global::Sims3.SimIFace.CAS;
    using global::Sims3.UI;
    using global::Sims3.UI.Hud;

    public sealed class NativeSpellCast : InteractionGameObjectHit<Sim, GameObject>
    {
        internal InteractionInstance Running;
        internal float StartingPower = float.NaN;

        protected override bool Run()
        {
            Definition definition = InteractionDefinition as Definition;
            if (definition == null || definition.Native == null) return Fail("it has no native spell");
            if (MagicCasters.IsCaster(Actor) && (MagicCasters.ReadRules(Actor).Suppressed || MagicSuppression.Blocks(Actor, Target))) return false;
            if (MagicCasters.NeedsHands(Actor) && !MagicCasters.EnsureHands(Actor) && !MagicWand.HasWand(Actor))
                return Fail("Magic Hands could not be placed in the caster's inventory");
            InteractionInstanceParameters original = GetInteractionParameters();
            InteractionInstanceParameters parameters = NativeWrapperPairs.Rebind(ref original, definition.Native, InteractionObjectPair.Tuning, false);
            Running = definition.Native.CreateInstanceFromParameters(ref parameters);
            if (Running == null) return Fail("the game did not create " + definition.Native.GetType().FullName);
            Running.SelectedObjects = SelectedObjects;
            StartingPower = MagicCasters.IsCaster(Actor) ? MagicCasters.PersonalPower(Actor, MagicCasters.ReadRules(Actor)) : float.NaN;
            NativeSpellCosts.BeginWrapper(Actor, this);
            try
            {
                bool completed = NativeWrapperExecution.Run(Actor, this, Running);
                if (completed) NativeSpellCosts.Charge(Actor, Running);
                return completed;
            }
            finally
            {
                NativeSpellCosts.EndWrapper(Actor, this);
                Running = null;
            }
        }

        public override ThumbnailKey GetIconKey()
        {
            return OccultActionIcons.Thumbnail(Actor);
        }

        private bool Fail(string reason)
        {
            JournalBootstrap.ReportOnce("Native spell cast", new InvalidOperationException("The cast stopped because " + reason + "."));
            return false;
        }

        public sealed class Definition : InteractionDefinition<Sim, GameObject, NativeSpellCast>, IHasTraitIcon, IHasMenuPathIcon, IOverridesVisualType
        {
            internal readonly InteractionDefinition Native;

            internal Definition(InteractionDefinition native)
            {
                Native = native;
            }

            public override InteractionTestResult Test(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback tooltip)
            {
                return SpellKnowledgeGates.TestNative(Native, ref parameters, ref tooltip);
            }

            protected override bool Test(Sim actor, GameObject target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            {
                return true;
            }

            public override string GetInteractionName(ref InteractionInstanceParameters parameters)
            {
                InteractionInstanceParameters original = parameters.CloneForNewInteraction(Native);
                return Native.GetInteractionName(ref original);
            }

            public override string[] GetPath(bool female)
            {
                return Native.GetPath(female);
            }

            public InteractionVisualTypes GetVisualType
            {
                get { IOverridesVisualType provider = Native as IOverridesVisualType; return provider == null ? InteractionVisualTypes.Standard : provider.GetVisualType; }
            }

            public ResourceKey GetTraitIcon(Sim sim, GameObject target)
            {
                return OccultActionIcons.For(sim);
            }

            public ResourceKey GetPathIcon(Sim sim, GameObject target)
            {
                return OccultActionIcons.For(sim);
            }
        }
    }

    internal static class InnateSpellTests
    {
        private const BuffNames PestilenceBlock = (BuffNames)0x804E0048B3B91820UL;
        private const BuffNames IceBlock = (BuffNames)0x804E0048B3B91830UL;
        private const BuffNames FireBlockA = (BuffNames)0xB82D0015B9294950UL;
        private const BuffNames FireBlockB = (BuffNames)0x04C800171BD46B80UL;
        private const BuffNames ToadBlockA = (BuffNames)0x804E0147B62F2560UL;
        private const BuffNames ToadBlockB = (BuffNames)0x04C8001714E6C330UL;
        private static readonly uint[] BusyRoles = { 140790011U, 140790015U, 209840865U, 246634757U, 230743240U };

        internal static bool Allows(TargetSpell spell, Sim actor, Sim target, ref GreyedOutTooltipCallback tooltip)
        {
            if (spell == null || actor == null || target == null || !SpellKnowledge.Knows(actor, spell.CatalogEntry)) return false;
            CastingRules rules = MagicCasters.ReadRules(actor);
            string id = spell.CatalogEntry.Id;
            bool selfAllowed = id == "good_luck" || id == "love" || id == "sunlight" || spell.CatalogEntry.Category == SpellCategory.Charm;
            if (!selfAllowed && actor == target) return false;
            if (!Social(actor, target)) return false;
            if (rules.Suppressed || MagicSuppression.Blocks(actor, target))
            {
                tooltip = InteractionInstance.CreateTooltipCallback(JournalText.Get("Arcana.Fairy.Cast.Suppressed"));
                return false;
            }
            if (MagicCasters.AvailablePower(actor, rules) + 0.005f < rules.FinalCost(spell.BaseCost, spell.Category, 1f))
            {
                tooltip = rules.Caster == CasterKind.Genie ? GenieMenu.SilentUnavailable :
                    InteractionInstance.CreateTooltipCallback(JournalText.Get("Arcana.Cast.NotEnoughPower"));
                return false;
            }
            BuffManager buffs = target.BuffManager;
            switch (id)
            {
                case "haunting":
                    if (HauntingEligibility.HasAvailableGhost()) return true;
                    tooltip = InteractionInstance.CreateTooltipCallback(HauntingEligibility.NoUrns(actor));
                    return false;
                case "pestilence":
                    return buffs == null || !buffs.HasElement(PestilenceBlock);
                case "ice_blast":
                    if (buffs != null && buffs.HasElement(IceBlock)) return false;
                    return NotPregnant(target, ref tooltip);
                case "fire_blast":
                    if (buffs != null && buffs.HasAnyElement(new BuffNames[] { FireBlockA, FireBlockB })) return false;
                    return NotPregnant(target, ref tooltip);
                case "toadification":
                    if (buffs != null && (buffs.HasElement(ToadBlockA) || buffs.HasElement(ToadBlockB))) return false;
                    if ((target.OccultManager != null && target.OccultManager.HasAnyOccultType()) || target.SimDescription.IsGhost) return false;
                    return !(target.Service is GrimReaper);
                default:
                    return true;
            }
        }

        private static bool NotPregnant(Sim target, ref GreyedOutTooltipCallback tooltip)
        {
            if (!target.SimDescription.IsPregnant) return true;
            string text = Localization.LocalizeString(target.IsFemale, "Gameplay/Actors/Sim:PregnantFailure");
            tooltip = delegate { return text; };
            return false;
        }

        private static bool Social(Sim actor, Sim target)
        {
            if (target.SimDescription.IsEP11Bot) return false;
            if (!actor.Posture.AllowsNormalSocials() || !target.Posture.AllowsNormalSocials()) return false;
            if (!actor.SimDescription.ShowSocialsOnSim) return false;
            if (!target.SimDescription.IsZombie)
            {
                if (!target.SimDescription.ShowSocialsOnSim) return false;
                if (!target.CanBeSocializedWith || !actor.CanBeSocializedWith) return false;
            }
            if (SocialComponent.IsInServicePreventingSocialization(target)) return false;
            if (target.SimDescription.AssignedRole != null)
            {
                uint role = (uint)target.SimDescription.AssignedRole.Type;
                if (Array.IndexOf(BusyRoles, role) >= 0) return false;
            }
            if (target.Service is GrimReaper) return false;
            IPreventSocialization blocker = target.CurrentInteraction as IPreventSocialization;
            if (blocker != null && !blocker.SocializationAllowed(actor, target)) return false;
            return !target.SimDescription.ChildOrBelow && !target.SimDescription.IsPet;
        }
    }

    internal static class InnateObjectTests
    {
        private const BuffNames StatueBlock = (BuffNames)0x804E0048B3B91840UL;
        private const Slot ConvertSlot = (Slot)0xA820F8A6U;

        internal static bool Allows(InteractionDefinition native, Sim actor, ref InteractionInstanceParameters parameters,
            ref GreyedOutTooltipCallback tooltip)
        {
            System.Type owner = native.GetType().DeclaringType;
            GameObject target = parameters.Target as GameObject;
            if (owner == null || actor == null || target == null || target.HasBeenDestroyed) return false;
            switch (owner.Name)
            {
                case "CastFireBlastTerrain":
                    return GroundTarget(actor, parameters.Hit);
                case "CastIceBlastTerrain":
                    return true;
                case "CastIceBlastPlumbing":
                    if (target.UpgradableComponent != null && target.UpgradableComponent.Unbreakable) return false;
                    return target.Repairable == null || !target.Repairable.Broken;
                case "CastFireBlastOnStatue":
                case "CastSunlightCharmOnStatue":
                    return Statue(actor, target as ISculptureFrozenSim);
                case "MagicallyUpgrade":
                    return Upgrade(native, target);
                case "CastConvert":
                    return target.GetContainedObject(ConvertSlot) == null;
                default:
                    return false;
            }
        }

        private static bool GroundTarget(Sim actor, GameObjectHit hit)
        {
            Lot lot = LotManager.GetLotAtPoint(hit.mPoint);
            if (lot == null || lot.LotId == ulong.MaxValue) return false;
            int type = (int)hit.mType;
            if (type >= 8 && type <= 11) return false;
            Route route = actor.CreateRoute();
            return route != null && route.IsPointRoutable(hit.mPoint);
        }

        private static bool Statue(Sim actor, ISculptureFrozenSim statue)
        {
            Sim frozen = statue == null ? null : statue.GetFrozenSim();
            if (frozen == null || frozen == actor || frozen.BuffManager == null || !frozen.BuffManager.HasElement(StatueBlock)) return false;
            return !frozen.SimDescription.ChildOrBelow && !frozen.SimDescription.IsPet;
        }

        private static bool Upgrade(InteractionDefinition definition, GameObject target)
        {
            FieldInfo selected = definition == null ? null : definition.GetType().GetField("SelectedUpgrade", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (selected == null || target.UpgradableComponent == null) return false;
            if (target.Repairable != null && target.Repairable.Broken) return false;
            int upgrade = Convert.ToInt32(selected.GetValue(definition));
            if (upgrade == 1) return target.Repairable != null && target.Repairable.HasChanceOfBreaking();
            ITelevision television = target as ITelevision;
            return upgrade != 10 || television == null || !television.HasAllChannels;
        }
    }

    internal static class SpellKnowledgeGates
    {
        private const BindingFlags StaticFields = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private static bool installed;
        private static readonly Dictionary<FieldInfo, InteractionDefinition> originalsByField = new Dictionary<FieldInfo, InteractionDefinition>();
        private static readonly Dictionary<FieldInfo, InteractionDefinition> installedByField = new Dictionary<FieldInfo, InteractionDefinition>();
        private static readonly Dictionary<Type, InteractionDefinition> wrappers = new Dictionary<Type, InteractionDefinition>();
        private static readonly Dictionary<string, TargetSpell.Definition> arcana = new Dictionary<string, TargetSpell.Definition>();
        private static readonly Dictionary<string, TargetSpell.Definition> simCastings = new Dictionary<string, TargetSpell.Definition>();
        private static readonly List<string> SimSpellNames = new List<string>(new string[] { "CastGoodLuckCharm", "CastLoveCharm",
            "CastSunlightCharm", "CastPestilenceCurse", "CastFireBlast", "CastIceBlast", "CastToadify", "CastHauntingCurse",
            "CastMotiveCharm", "CastMotiveCurse" });
        private static readonly Dictionary<InteractionTuning, InteractionTuning> openedTunings = new Dictionary<InteractionTuning, InteractionTuning>();
        private static readonly CommodityKind[] Motives = { CommodityKind.Bladder, CommodityKind.Hunger, CommodityKind.Energy,
            CommodityKind.Hygiene, CommodityKind.Fun, CommodityKind.Social };
        private static readonly FieldInfo SpellLevels = typeof(MagicWand).GetField("kSpellLevels", StaticFields);
        private static readonly FieldInfo CharmLevels = typeof(MagicWand).GetField("kMotiveCharmUnlockLevels", StaticFields);
        private static readonly FieldInfo CurseLevels = typeof(MagicWand).GetField("kMotiveCurseUnlockLevels", StaticFields);

        internal static void Restore()
        {
            foreach (KeyValuePair<FieldInfo, InteractionDefinition> entry in originalsByField)
                if (entry.Key.GetValue(null) == installedByField[entry.Key]) entry.Key.SetValue(null, entry.Value);
            originalsByField.Clear();
            installedByField.Clear();
            wrappers.Clear();
            arcana.Clear();
            simCastings.Clear();
            openedTunings.Clear();
            installed = false;
        }

        internal static bool Installed { get { return installed; } }

        internal static bool UsesArcanaCasting(string name) { return SimSpellNames.Contains(name); }

        internal static TargetSpell.Definition SimCasting(SpellEntry entry)
        {
            TargetSpell.Definition definition;
            return entry != null && simCastings.TryGetValue(entry.Id, out definition) ? definition : null;
        }

        private static string ThirstCastingKey(SpellEntry entry) { return entry.Id + ":VampireThirst"; }

        private static TargetSpell.Definition SimCasting(SpellEntry entry, CommodityKind motive)
        {
            if (entry == null) return null;
            if (motive != CommodityKind.VampireThirst) return SimCasting(entry);
            TargetSpell.Definition definition;
            return simCastings.TryGetValue(ThirstCastingKey(entry), out definition) ? definition : null;
        }

        private static TargetSpell.Definition SimCasting(SpellEntry entry, InteractionDefinition native)
        {
            MagicWand.CastMotiveCharm.Definition charm = native as MagicWand.CastMotiveCharm.Definition;
            if (charm != null) return SimCasting(entry, charm.mMotiveAffected);
            MagicWand.CastMotiveCurse.Definition curse = native as MagicWand.CastMotiveCurse.Definition;
            if (curse != null) return SimCasting(entry, curse.mMotiveAffected);
            return SimCasting(entry);
        }

        internal static bool InnateCastable(SpellEntry entry)
        {
            return SimCasting(entry) != null || NativeSpellCastable(entry);
        }

        internal static TargetSpell.Definition Casting(string name)
        {
            TargetSpell.Definition definition;
            return arcana.TryGetValue(name, out definition) ? definition : null;
        }

        internal static void Prepare()
        {
            SpellKnowledgeRegistration.Register();
            JournalBootstrap.TryRun("Registering Genie Magic", GenieMagicRegistration.Register);
            if (installed) { PrepareGenieAbilities(); return; }
            if (arcana.Count == 0)
            {
                arcana.Add("CastGoodLuckCharm", new TargetSpell.GoodLuckCharm());
                arcana.Add("CastLoveCharm", new TargetSpell.LoveCharm());
                arcana.Add("CastIceBlast", new TargetSpell.IceBlast());
                arcana.Add("CastSunlightCharm", new TargetSpell.SunlightCharm());
                arcana.Add("CastPestilenceCurse", new TargetSpell.PestilenceCurse());
                arcana.Add("CastHauntingCurse", new TargetSpell.HauntingCurse());
            }
            if (simCastings.Count == 0) JournalBootstrap.TryRun("Preparing Sim spell castings", PrepareSimCastings);
            foreach (TargetSpell.Definition definition in arcana.Values)
            {
                if (definition.Spell.Stock == null) throw new InvalidOperationException("Missing native casting descriptor.");
            }
            PrepareWrappers();
        }

        private static void PrepareSimCastings()
        {
            Dictionary<string, TargetSpell.Definition> built = new Dictionary<string, TargetSpell.Definition>();
            foreach (TargetSpell.Definition definition in arcana.Values) built[definition.Spell.CatalogEntry.Id] = definition;
            TargetSpell.Definition fire = new TargetSpell.FireBlast();
            TargetSpell.Definition toad = new TargetSpell.Toadify();
            built[fire.Spell.CatalogEntry.Id] = fire;
            built[toad.Spell.CatalogEntry.Id] = toad;
            int[] charmLevels = (int[])CharmLevels.GetValue(null);
            int[] curseLevels = (int[])CurseLevels.GetValue(null);
            foreach (SpellEntry entry in SpellCatalog.Entries)
            {
                if (entry.MotiveIndex < 0 || entry.Learning == SpellLearning.NativeDisabled) continue;
                int[] levels = entry.Category == SpellCategory.Charm ? charmLevels : curseLevels;
                CommodityKind motive = MotiveAt(entry.MotiveIndex);
                built[entry.Id] = TargetSpell.MotiveSpell.Create(entry, motive, levels[entry.MotiveIndex]);

                if (motive == CommodityKind.Hunger)
                    built[ThirstCastingKey(entry)] = TargetSpell.MotiveSpell.Create(entry, CommodityKind.VampireThirst, levels[entry.MotiveIndex]);
            }
            foreach (KeyValuePair<string, TargetSpell.Definition> pair in built) simCastings[pair.Key] = pair.Value;
        }

        private static void PrepareWrappers()
        {
            List<string> names = new List<string>(SimSpellNames);
            names.AddRange(new string[] { "CastFireBlastTerrain", "CastIceBlastTerrain", "CastIceBlastPlumbing", "CastFireBlastOnStatue",
                "CastSunlightCharmOnStatue", "CastReanimate", "CastConvert", "CastRestoration", "MagicallyUpgrade" });
            List<KeyValuePair<FieldInfo, InteractionDefinition>> originals = new List<KeyValuePair<FieldInfo, InteractionDefinition>>();
            foreach (string name in names)
            {
                Type type = typeof(MagicWand).GetNestedType(name, BindingFlags.Public | BindingFlags.NonPublic);
                FieldInfo singleton = type == null ? null : type.GetField("Singleton", StaticFields);
                if (singleton == null) throw new InvalidOperationException("Missing native spell singleton: " + name);
                originals.Add(new KeyValuePair<FieldInfo, InteractionDefinition>(singleton, (InteractionDefinition)singleton.GetValue(null)));
            }
            FieldInfo apple = typeof(TraitFunctions.ConjureApple).GetField("Singleton", StaticFields);
            if (apple == null) throw new InvalidOperationException("Missing native Conjure Apple singleton.");
            originals.Add(new KeyValuePair<FieldInfo, InteractionDefinition>(apple, (InteractionDefinition)apple.GetValue(null)));
            int wrapped = 0;
            foreach (KeyValuePair<FieldInfo, InteractionDefinition> original in originals)
            {
                if (original.Value != null && original.Value.GetType().DeclaringType == original.Key.DeclaringType &&
                    WrapSingleton(original.Key, original.Value)) wrapped++;
            }
            if (wrapped == 0) throw new InvalidOperationException("No native spell could be wrapped.");
            installed = true;
            PrepareGenieAbilities();
        }

        private static void PrepareGenieAbilities()
        {
            JournalBootstrap.TryRun("Wrapping Genie abilities", delegate
            {
                foreach (KeyValuePair<FieldInfo, InteractionDefinition> ability in GenieAbilities.Singletons())
                    if (!(ability.Value is GenieAbilityDefinition) && GenieAbilities.For(ability.Value) != null) WrapSingleton(ability.Key, ability.Value);
            });
        }

        private static bool WrapSingleton(FieldInfo singleton, InteractionDefinition native)
        {
            try
            {
                InteractionDefinition wrapper = Wrap(native);
                singleton.SetValue(null, wrapper);
                originalsByField[singleton] = native;
                installedByField[singleton] = wrapper;
                wrappers[native.GetType()] = wrapper;
                return true;
            }
            catch (ResetException)
            {
                throw;
            }
            catch (Exception error)
            {
                try
                {
                    singleton.SetValue(null, native);
                }
                catch (Exception)
                {
                }
                wrappers.Remove(native.GetType());
                JournalBootstrap.ReportOnce("Wrapping " + native.GetType().FullName, error);
                return false;
            }
        }

        internal static InteractionDefinition Wrap(InteractionDefinition native)
        {
            if (native is KnowledgeSpellDefinition || native is GenieAbilityDefinition) return native;
            if (GenieAbilities.For(native) != null) return GenieAbilities.Wrap(native);
            if (native.GetType().DeclaringType == typeof(TraitFunctions.ConjureApple)) return WrapAbility(native);
            return native is IUsableDuringFire ? WrapFireSpell(native) : WrapSpell(native);
        }

        private static InteractionDefinition WrapAbility(InteractionDefinition native)
        {
            return native is InnateAbilityDefinition ? native : new InnateAbilityDefinition(native);
        }

        private static InteractionDefinition WrapFireSpell(InteractionDefinition native)
        {
            return new FireKnowledgeSpellDefinition(native);
        }

        private static InteractionDefinition WrapSpell(InteractionDefinition native)
        {
            return new KnowledgeSpellDefinition(native);
        }

        internal static void InstallFor(GameObject target)
        {
            if (target == null || target.HasBeenDestroyed) return;
            GenieRain.Install(target as Sims3.Gameplay.Objects.Environment.WeatherStone);
            Replace(target.Interactions);
            if (target.ItemComp != null) Replace(target.ItemComp.InteractionsInventory);
            Sim sim = target as Sim;
            if (sim != null) Replace(sim.SoloInteractions);
            SpellKnowledge.EnsureStarting(sim);
            if (MagicCasters.IsInnateCaster(sim)) JournalBootstrap.TryRun("Adding Genie Magic", delegate { MagicCasters.EnsureSkill(sim); });
            if (sim != null) JournalBootstrap.TryRun("Updating Magic Hands", delegate { MagicCasters.UpdateHands(sim); });
            if (sim != null) JournalBootstrap.TryRun("Adding Genie verbs", delegate { AddGenieVerbs(sim); });
            if (sim != null) JournalBootstrap.TryRun("Adding Fairy powers", delegate { FairyVerbs.Install(sim); });
            if (sim != null) JournalBootstrap.TryRun("Grouping Fairy actions", delegate { FairyMenu.Install(sim); });
            else JournalBootstrap.TryRun("Binding Fairy traps", delegate { FairyMenu.InstallObject(target); });
            if (sim != null) JournalBootstrap.TryRun("Adding Homeward", delegate { EnchantedHomeward.Install(sim); });
            if (sim != null) JournalBootstrap.TryRun("Adding enchantment actions", delegate { EnchantmentNative.Install(sim); });
            else JournalBootstrap.TryRun("Adding enchanting", delegate { EnchantObject.Install(target); });
            if (MagicCasters.IsCaster(sim) && sim.InteractionQueue != null)
            {
                List<InteractionInstance> queued = new List<InteractionInstance>(sim.InteractionQueue.InteractionList);
                foreach (InteractionInstance interaction in queued)
                {
                    SpellEntry entry = EntryFor(interaction.InteractionDefinition);
                    if (entry != null && !SpellKnowledge.Knows(sim, entry))
                        sim.InteractionQueue.CancelInteraction(interaction, false);
                }
            }
        }

        private static void AddGenieVerbs(Sim sim)
        {
            sim.AddInteraction(DelicateCasting.Singleton, true);
            sim.AddInteraction(LampRetreat.Singleton, true);
            sim.AddInteraction(HeartsDesire.Singleton, true);
            GenieWishMenu.Install(sim);
            foreach (InteractionDefinition blessing in GenieBlessing.Singletons) sim.AddInteraction(blessing, true);
        }

        private static void Replace(List<InteractionObjectPair> pairs)
        {
            if (pairs == null) return;
            for (int i = 0; i < pairs.Count; i++)
            {
                InteractionObjectPair pair = pairs[i];
                if (pair == null || pair.InteractionDefinition == null || pair is KnowledgePair) continue;
                InteractionDefinition native = NativeOf(pair.InteractionDefinition);
                InteractionDefinition wrapper;
                if (native != null)
                {
                    InteractionTuning tuning = new InteractionObjectPair(native, pair.Target).Tuning;
                    if (InnateCastable(EntryFor(native))) tuning = OpenTuning(tuning);
                    pairs[i] = new KnowledgePair(pair.InteractionDefinition, pair.Target, tuning);
                }
                else if (wrappers.TryGetValue(pair.InteractionDefinition.GetType(), out wrapper))
                {
                    InteractionTuning tuning = pair.Tuning;
                    if (InnateCastable(EntryFor(pair.InteractionDefinition))) tuning = OpenTuning(tuning);
                    pairs[i] = new KnowledgePair(wrapper, pair.Target, tuning);
                }
            }
        }

        internal static InteractionTuning OpenTuning(InteractionTuning tuning)
        {
            if (tuning == null || tuning.Availability == null) return tuning;
            InteractionTuning copy;
            if (openedTunings.ContainsValue(tuning)) return tuning;
            if (openedTunings.TryGetValue(tuning, out copy)) return copy;
            copy = (InteractionTuning)NativeSpellCosts.CloneMethod.Invoke(tuning, null);
            Availability availability = (Availability)NativeSpellCosts.CloneMethod.Invoke(tuning.Availability, null);
            copy.Availability = availability;
            OccultTypes innate = OccultTypes.Fairy | OccultTypes.Genie;
            if (availability.OccultRestrictionType == OccultRestrictionType.Inclusive) availability.OccultRestrictions |= innate;
            else if (availability.OccultRestrictionType == OccultRestrictionType.Exclusive) availability.OccultRestrictions &= ~innate;
            if (availability.SkillThresholdType == SkillNames.Spellcasting) availability.SkillThresholdType = SkillNames.None;
            openedTunings.Add(tuning, copy);
            return copy;
        }

        internal static InteractionTuning TuningFor(InteractionDefinition native, IGameObject target, Sim actor)
        { return TuningFor(native, target, actor, null); }

        internal static InteractionTuning TuningFor(InteractionDefinition native, IGameObject target, Sim actor, InteractionTuning incoming)
        {
            if (native == null || target == null) return null;
            InteractionTuning tuning = new InteractionObjectPair(native, target).Tuning;
            return Installed && MagicCasters.IsCaster(actor) && InnateCastable(EntryFor(native)) ? OpenTuning(incoming ?? tuning) : tuning;
        }

        private static bool IsSimSpell(InteractionDefinition native)
        {
            Type owner = native == null ? null : native.GetType().DeclaringType;
            return owner != null && SimSpellNames.Contains(owner.Name);
        }

        private static InteractionDefinition NativeOf(InteractionDefinition definition)
        {
            KnowledgeSpellDefinition spell = definition as KnowledgeSpellDefinition;
            if (spell != null) return spell.Native;
            InnateAbilityDefinition ability = definition as InnateAbilityDefinition;
            if (ability != null) return ability.Native;
            GenieAbilityDefinition genie = definition as GenieAbilityDefinition;
            return genie == null ? null : genie.Native;
        }

        internal static SpellEntry EntryFor(InteractionDefinition definition)
        {
            KnowledgeSpellDefinition wrapper = definition as KnowledgeSpellDefinition;
            if (wrapper != null) definition = wrapper.Native;
            NativeSpellCast.Definition innateCast = definition as NativeSpellCast.Definition;
            if (innateCast != null) definition = innateCast.Native;
            if (definition == null) return null;
            Type owner = definition.GetType().DeclaringType;
            if (owner == null || owner.DeclaringType != typeof(MagicWand)) return null;
            string name = owner.Name;
            if (name == "CastFireBlastTerrain" || name == "CastFireBlastOnStatue") name = "CastFireBlast";
            if (name == "CastIceBlastTerrain" || name == "CastIceBlastPlumbing") name = "CastIceBlast";
            if (name == "CastSunlightCharmOnStatue") name = "CastSunlightCharm";
            CommodityKind motive = CommodityKind.None;
            MagicWand.CastMotiveCharm.Definition charm = definition as MagicWand.CastMotiveCharm.Definition;
            MagicWand.CastMotiveCurse.Definition curse = definition as MagicWand.CastMotiveCurse.Definition;
            if (charm != null) motive = charm.mMotiveAffected;
            if (curse != null) motive = curse.mMotiveAffected;
            if (motive == CommodityKind.VampireThirst) motive = CommodityKind.Hunger;
            foreach (SpellEntry entry in SpellCatalog.Entries)
            {
                if (entry.NativeClass != name) continue;
                if (entry.MotiveIndex < 0 || MotiveAt(entry.MotiveIndex) == motive) return entry;
            }
            return null;
        }

        internal static InteractionDefinition Implementation(InteractionDefinition native, Sim actor)
        {
            if (native == null || !Installed) return native;
            SpellEntry entry = EntryFor(native);
            if (MagicCasters.IsInnateCaster(actor))
            {
                if (!SpellKnowledge.Knows(actor, entry)) return null;
                if (IsSimSpell(native)) return SimCasting(entry, native);
                if (!NativeSpellCastable(entry)) return null;
                return new NativeSpellCast.Definition(native);
            }
            if (!CastingContext.IsWitch(actor)) return native;
            if (!SpellKnowledge.Knows(actor, entry)) return null;
            Type owner = native.GetType().DeclaringType;
            TargetSpell.Definition casting = owner == null ? null : Casting(owner.Name);
            if (casting == null && IsSimSpell(native)) casting = SimCasting(entry, native);
            if (casting != null) return casting;
            return entry == null ? native : new NativeSpellCast.Definition(native);
        }

        private static CommodityKind MotiveAt(int index)
        {
            return Motives[index];
        }

        internal static InteractionTestResult TestNative(InteractionDefinition native, ref InteractionInstanceParameters parameters,
            ref GreyedOutTooltipCallback tooltip)
        {
            if (native == null || parameters.Actor == null || parameters.Target == null) return InteractionTestResult.Def_TestFailed;
            Sim actor = parameters.Actor as Sim;
            if (!Installed)
            {
                InteractionInstanceParameters vanilla = NativeWrapperPairs.Rebind(ref parameters, native, new InteractionObjectPair(native, parameters.Target).Tuning, false);
                return native.Test(ref vanilla, ref tooltip);
            }
            if (MagicCasters.IsInnateCaster(actor))
            {
                return TestInnate(native, actor, ref parameters, ref tooltip) ? InteractionTestResult.Pass : InteractionTestResult.Def_TestFailed;
            }
            InteractionInstanceParameters original = parameters.CloneForNewInteraction(native);
            original.SetInteractionObjectPair(new KnowledgePair(native, parameters.Target, TuningFor(native, parameters.Target, actor)));
            if (!CastingContext.IsWitch(actor)) return native.Test(ref original, ref tooltip);
            SpellEntry entry = EntryFor(native);
            if (entry == null || !SpellKnowledge.Knows(actor, entry)) return InteractionTestResult.Def_TestFailed;
            CastingRules rules = MagicCasters.ReadRules(actor);
            if (rules.Suppressed || MagicSuppression.Blocks(actor, parameters.Target as GameObject))
            {
                tooltip = InteractionInstance.CreateTooltipCallback(JournalText.Get("Arcana.Fairy.Cast.Suppressed"));
                return InteractionTestResult.Def_TestFailed;
            }
            bool hands = IsSimSpell(native) && !MagicWand.HasWand(actor) && CastingContext.HasPracticallyMagic(actor);
            OccultWitch witch = hands ? actor.OccultManager.GetOccultType(OccultTypes.Witch) as OccultWitch : null;
            bool wasCasting = witch != null && witch.IsCastingSpell;
            try
            {
                if (witch != null) witch.IsCastingSpell = true;
                using (new AvailabilityScope(false)) return native.Test(ref original, ref tooltip);
            }
            finally
            {
                if (witch != null) witch.IsCastingSpell = wasCasting;
            }
        }

        private static bool TestInnate(InteractionDefinition native, Sim actor, ref InteractionInstanceParameters parameters,
            ref GreyedOutTooltipCallback tooltip)
        {
            SpellEntry entry = EntryFor(native);
            Sim target = parameters.Target as Sim;
            if (target != null)
            {
                TargetSpell.Definition casting = SimCasting(entry, native);
                return casting != null && InnateSpellTests.Allows(casting.Spell, actor, target, ref tooltip);
            }
            if (!NativeSpellCastable(entry) || !SpellKnowledge.Knows(actor, entry)) return false;
            CastingRules rules = MagicCasters.ReadRules(actor);
            MagicSpell spell = MagicSpell.For(entry);
            if (rules.Suppressed || MagicSuppression.Blocks(actor, parameters.Target as GameObject))
            {
                tooltip = InteractionInstance.CreateTooltipCallback(JournalText.Get("Arcana.Fairy.Cast.Suppressed"));
                return false;
            }
            if (MagicCasters.AvailablePower(actor, rules) + 0.005f < rules.FinalCost(entry.Cost, spell, 1f))
            {
                tooltip = rules.Caster == CasterKind.Genie ? GenieMenu.SilentUnavailable :
                    InteractionInstance.CreateTooltipCallback(JournalText.Get("Arcana.Cast.NotEnoughPower"));
                return false;
            }
            return InnateObjectTests.Allows(native, actor, ref parameters, ref tooltip);
        }

        private static bool NativeSpellCastable(SpellEntry entry)
        {
            if (entry == null) return false;
            return entry.Id == "fire_blast" || entry.Id == "ice_blast" || entry.Id == "sunlight" || entry.Id == "upgrade" || entry.Id == "conversion";
        }

        private sealed class AvailabilityScope : IDisposable
        {
            private readonly FieldInfo[] fields;
            private readonly int[][] originals;
            private int replaced;
            internal AvailabilityScope(bool motives)
            {
                fields = motives ? new FieldInfo[] { SpellLevels, CharmLevels, CurseLevels } : new FieldInfo[] { SpellLevels };
                originals = new int[fields.Length][];
                try
                {
                    for (; replaced < fields.Length; replaced++)
                    {
                        originals[replaced] = (int[])fields[replaced].GetValue(null);
                        fields[replaced].SetValue(null, new int[originals[replaced].Length]);
                    }
                }
                catch { Dispose(); throw; }
            }
            public void Dispose()
            {
                while (replaced > 0)
                {
                    replaced--;
                    fields[replaced].SetValue(null, originals[replaced]);
                }
            }
        }

        internal static void Expand(InteractionDefinition native, InteractionObjectPair pair, IActor actor, List<InteractionObjectPair> results)
        {
            List<InteractionObjectPair> expanded = new List<InteractionObjectPair>();
            Sim sim = actor as Sim;
            bool caster = Installed && MagicCasters.IsCaster(sim);
            bool charms = native is MagicWand.CastMotiveCharm.Definition;
            if ((charms || native is MagicWand.CastMotiveCurse.Definition) && caster && MagicCasters.IsInnateCaster(sim))
            {
                AddInnateMotives(charms ? SpellCategory.Charm : SpellCategory.Curse, pair.Target, expanded);
            }
            else if (caster)
            {
                using (new AvailabilityScope(true)) native.AddInteractions(new InteractionObjectPair(native, pair.Target), actor, expanded);
            }
            else native.AddInteractions(new InteractionObjectPair(native, pair.Target), actor, expanded);
            foreach (InteractionObjectPair item in expanded)
            {
                SpellEntry entry = EntryFor(item.InteractionDefinition);
                if (caster && (entry == null || !SpellKnowledge.Knows(sim, entry))) continue;
                MagicWand.CastMotiveCharm.Definition charm = item.InteractionDefinition as MagicWand.CastMotiveCharm.Definition;
                MagicWand.CastMotiveCurse.Definition curse = item.InteractionDefinition as MagicWand.CastMotiveCurse.Definition;
                if (entry != null && entry.MotiveIndex >= 0)
                {
                    if (charm != null) charm.mSpellLevel = ((int[])CharmLevels.GetValue(null))[entry.MotiveIndex];
                    if (curse != null) curse.mSpellLevel = ((int[])CurseLevels.GetValue(null))[entry.MotiveIndex];
                }
                InteractionTuning tuning = caster && Installed && InnateCastable(entry) ? OpenTuning(item.Tuning) : item.Tuning;
                results.Add(new KnowledgePair(Installed ? Wrap(item.InteractionDefinition) : item.InteractionDefinition, item.Target, tuning));
            }
        }

        private static void AddInnateMotives(SpellCategory category, IGameObject target, List<InteractionObjectPair> expanded)
        {
            Sim sim = target as Sim;
            bool vampire = sim != null && sim.SimDescription != null && sim.SimDescription.IsVampire;
            foreach (SpellEntry entry in SpellCatalog.Entries)
            {
                if (entry.MotiveIndex < 0 || entry.Category != category) continue;
                CommodityKind motive = MotiveAt(entry.MotiveIndex);
                if (vampire && motive == CommodityKind.Hunger) motive = CommodityKind.VampireThirst;
                TargetSpell.Definition casting = SimCasting(entry, motive);
                if (casting != null) expanded.Add(new InteractionObjectPair(casting.Spell.Stock, target));
            }
        }
    }

    internal sealed class KnowledgePair : InteractionObjectPair
    {
        internal KnowledgePair(InteractionDefinition definition, IGameObject target, InteractionTuning tuning) : base(definition, target, tuning) { }
    }

    // Preserve explicit tuning and callbacks on the outer interaction when cloning native parameters.
    internal sealed class TunedCallbackPair : IopWithCallbacks
    {
        internal TunedCallbackPair(InteractionDefinition definition, IGameObject target, InteractionTuning tuning,
            Callback started, Callback completed, Callback failed)
            : base(definition, target, tuning, started, completed, failed) { }
    }

    internal static class NativeWrapperPairs
    {
        internal static string Name(InteractionDefinition native, IActor actor, IGameObject target)
        {
            return native == null ? String.Empty : native.GetInteractionName(actor, target, new InteractionObjectPair(native, target));
        }

        internal static string Name(InteractionDefinition native, ref InteractionInstanceParameters parameters)
        {
            if (native == null) return String.Empty;
            InteractionInstanceParameters original = parameters.CloneForNewInteraction(native);
            return native.GetInteractionName(ref original);
        }

        internal static void PopulatePicker(InteractionDefinition native, ref InteractionInstanceParameters parameters,
            out List<ObjectPicker.TabInfo> tabs, out List<ObjectPicker.HeaderInfo> headers, out int selectable)
        {
            if (native == null) { tabs = null; headers = null; selectable = 0; return; }
            InteractionInstanceParameters original = parameters.CloneForNewInteraction(native);
            native.PopulatePieMenuPicker(ref original, out tabs, out headers, out selectable);
        }

        internal static InteractionInstance Create(InteractionDefinition wrapper, InteractionDefinition native,
            IGameObject target, IActor actor, InteractionPriority priority, bool autonomous, bool cancellable)
        {
            if (native == null || actor == null || target == null) return null;
            InteractionInstanceParameters parameters = new InteractionInstanceParameters(
                new InteractionObjectPair(native, target), actor, priority, autonomous, cancellable);
            return wrapper.CreateInstanceFromParameters(ref parameters);
        }

        internal static InteractionInstanceParameters Rebind(ref InteractionInstanceParameters parameters,
            InteractionDefinition definition, InteractionTuning tuning, bool keepCallbacks)
        {
            InteractionInstanceParameters copy = parameters;
            IopWithCallbacks callbacks = keepCallbacks ? parameters.InteractionObjectPair as IopWithCallbacks : null;
            if (callbacks != null)
                copy.SetInteractionObjectPair(new TunedCallbackPair(definition, parameters.Target, tuning,
                    delegate(Sim actor, float progress) { callbacks.CallbackOnStart(actor); },
                    delegate(Sim actor, float progress) { callbacks.CallbackOnCompletion(actor); },
                    delegate(Sim actor, float progress) { callbacks.CallbackOnFailure(actor); }));
            else copy.SetInteractionObjectPair(new KnowledgePair(definition, parameters.Target, tuning));
            return copy;
        }

        internal static InteractionInstance WithCallbacks(InteractionDefinition definition, IGameObject target, IActor actor,
            InteractionPriority priority, bool autonomous, bool cancellable, InteractionTuning tuning,
            Callback started, Callback completed, Callback failed)
        {
            if (definition == null || target == null || actor == null) return null;
            InteractionInstanceParameters parameters = new InteractionInstanceParameters(
                new TunedCallbackPair(definition, target, tuning, started, completed, failed), actor, priority, autonomous, cancellable);
            return definition.CreateInstanceFromParameters(ref parameters);
        }
    }

    // Forward cancellation to the native child; RunInteraction owns its stack and cleanup.
    internal sealed class NativeWrapperExecution : IDisposable
    {
        private readonly InteractionQueue queue;
        private readonly InteractionInstance outer, inner;
        private NativeWrapperExecution(Sim actor, InteractionInstance outer, InteractionInstance inner)
        {
            this.outer = outer; this.inner = inner;
            queue = actor == null ? null : actor.InteractionQueue;
            if (queue != null) queue.QueueChanged += SyncCancellation;
        }
        private void SyncCancellation()
        {
            if (!outer.Cancelled) return;
            inner.CancelledReason = outer.CancelledReason;
            inner.Cancelled = true;
        }
        internal static bool Run(Sim actor, InteractionInstance outer, InteractionInstance inner)
        {
            if (inner == null) return false;
            using (NativeWrapperExecution execution = new NativeWrapperExecution(actor, outer, inner))
            {
                execution.SyncCancellation();

                if (outer.Cancelled) { inner.Cleanup(); return false; }
                return inner.RunInteraction();
            }
        }
        public void Dispose() { if (queue != null) queue.QueueChanged -= SyncCancellation; }
    }

    [Persistable]
    internal class KnowledgeSpellDefinition : InteractionDefinition, IHasTraitIcon, IHasMenuPathIcon, IOverridesVisualType
    {
        internal InteractionDefinition Native;
        internal KnowledgeSpellDefinition(InteractionDefinition native) { Native = native; }
        public InteractionVisualTypes GetVisualType { get { IOverridesVisualType provider = Native as IOverridesVisualType; return provider == null ? InteractionVisualTypes.Standard : provider.GetVisualType; } }
        public ResourceKey GetTraitIcon(Sim sim, GameObject target) { return OccultActionIcons.For(sim); }
        public ResourceKey GetPathIcon(Sim sim, GameObject target) { return OccultActionIcons.For(sim); }
        public string[] GetPath(bool female) { return Native == null ? new string[0] : Native.GetPath(female); }
        public string GetInteractionName(IActor actor, IGameObject target, InteractionObjectPair pair)
        { return NativeWrapperPairs.Name(Native, actor, target); }
        public string GetInteractionName(ref InteractionInstanceParameters parameters)
        { return NativeWrapperPairs.Name(Native, ref parameters); }
        public InteractionTestResult Test(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback tooltip)
        { return SpellKnowledgeGates.TestNative(Native, ref parameters, ref tooltip); }
        public void AddInteractions(InteractionObjectPair pair, IActor actor, List<InteractionObjectPair> results)
        { if (Native != null) SpellKnowledgeGates.Expand(Native, pair, actor, results); }
        public InteractionInstance CreateInstanceFromParameters(ref InteractionInstanceParameters parameters)
        {
            Sim actor = parameters.Actor as Sim;
            InteractionDefinition implementation = SpellKnowledgeGates.Implementation(Native, actor);
            if (implementation == null) return null;
            if (parameters.Target == null || parameters.Actor == null) return null;
            InteractionInstanceParameters original = NativeWrapperPairs.Rebind(ref parameters, implementation,
                SpellKnowledgeGates.TuningFor(Native, parameters.Target, actor, parameters.InteractionObjectPair == null ? null : parameters.InteractionObjectPair.Tuning), true);
            return implementation.CreateInstanceFromParameters(ref original);
        }
        public InteractionInstance CreateInstance(IGameObject target, IActor actor, InteractionPriority priority, bool autonomous, bool cancellable)
        { return NativeWrapperPairs.Create(this, Native, target, actor, priority, autonomous, cancellable); }
        public InteractionInstance CreateInstanceWithCallbacks(IGameObject target, IActor actor, InteractionPriority priority, bool autonomous,
            bool cancellable, Callback started, Callback completed, Callback failed)
        {
            InteractionDefinition implementation = SpellKnowledgeGates.Implementation(Native, actor as Sim);
            if (implementation == null || target == null || actor == null) return null;
            if (implementation == Native) return Native.CreateInstanceWithCallbacks(target, actor, priority, autonomous, cancellable, started, completed, failed);
            return NativeWrapperPairs.WithCallbacks(implementation, target, actor, priority, autonomous, cancellable,
                SpellKnowledgeGates.TuningFor(Native, target, actor as Sim), started, completed, failed);
        }
        public void PopulatePieMenuPicker(ref InteractionInstanceParameters parameters, out List<ObjectPicker.TabInfo> tabs,
            out List<ObjectPicker.HeaderInfo> headers, out int selectable)
        { NativeWrapperPairs.PopulatePicker(Native, ref parameters, out tabs, out headers, out selectable); }
        public MenuItem.ObjectPickerTitleDelegate GetPickerTitleDelegate() { return Native == null ? null : Native.GetPickerTitleDelegate(); }
    }

    [Persistable]
    internal sealed class FireKnowledgeSpellDefinition : KnowledgeSpellDefinition, IUsableDuringFire
    {
        internal FireKnowledgeSpellDefinition(InteractionDefinition native) : base(native) { }
    }

    [Persistable]
    internal sealed class InnateAbilityDefinition : InteractionDefinition, ISoloInteractionDefinition, IHasTraitIcon, IHasMenuPathIcon, IOverridesVisualType
    {
        internal InteractionDefinition Native;
        internal InnateAbilityDefinition(InteractionDefinition native) { Native = native; }
        public InteractionVisualTypes GetVisualType { get { IOverridesVisualType provider = Native as IOverridesVisualType; return provider == null ? InteractionVisualTypes.Standard : provider.GetVisualType; } }
        public ResourceKey GetTraitIcon(Sim sim, GameObject target) { return OccultActionIcons.For(sim); }
        public ResourceKey GetPathIcon(Sim sim, GameObject target) { return OccultActionIcons.For(sim); }
        public string[] GetPath(bool female) { return Native == null ? new string[0] : Native.GetPath(female); }
        public string GetInteractionName(IActor actor, IGameObject target, InteractionObjectPair pair)
        { return NativeWrapperPairs.Name(Native, actor, target); }
        public string GetInteractionName(ref InteractionInstanceParameters parameters)
        { return NativeWrapperPairs.Name(Native, ref parameters); }
        public InteractionTestResult Test(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback tooltip)
        { if (Native == null || parameters.Target == null || parameters.Actor == null) return InteractionTestResult.Def_TestFailed; InteractionInstanceParameters original = parameters.CloneForNewInteraction(Native); return Native.Test(ref original, ref tooltip); }
        public void AddInteractions(InteractionObjectPair pair, IActor actor, List<InteractionObjectPair> results)
        {
            List<InteractionObjectPair> expanded = new List<InteractionObjectPair>();
            Native.AddInteractions(new InteractionObjectPair(Native, pair.Target), actor, expanded);
            foreach (InteractionObjectPair item in expanded)
                results.Add(new KnowledgePair(SpellKnowledgeGates.Wrap(item.InteractionDefinition), item.Target, item.Tuning));
        }
        public InteractionInstance CreateInstanceFromParameters(ref InteractionInstanceParameters parameters)
        {
            if (Native == null || parameters.Target == null || parameters.Actor == null) return null;
            InteractionInstanceParameters original = NativeWrapperPairs.Rebind(ref parameters, Native,
                new InteractionObjectPair(Native, parameters.Target).Tuning, true);
            InteractionInstance instance = Native.CreateInstanceFromParameters(ref original);
            NativeSpellCosts.UseFixedAppleCost(instance, parameters.Actor as Sim);
            return instance;
        }
        public InteractionInstance CreateInstance(IGameObject target, IActor actor, InteractionPriority priority, bool autonomous, bool cancellable)
        { return NativeWrapperPairs.Create(this, Native, target, actor, priority, autonomous, cancellable); }
        public InteractionInstance CreateInstanceWithCallbacks(IGameObject target, IActor actor, InteractionPriority priority, bool autonomous,
            bool cancellable, Callback started, Callback completed, Callback failed)
        {
            if (Native == null || target == null || actor == null) return null;
            InteractionInstance instance = Native.CreateInstanceWithCallbacks(target, actor, priority, autonomous, cancellable, started, completed, failed);
            NativeSpellCosts.UseFixedAppleCost(instance, actor as Sim);
            return instance;
        }
        public void PopulatePieMenuPicker(ref InteractionInstanceParameters parameters, out List<ObjectPicker.TabInfo> tabs,
            out List<ObjectPicker.HeaderInfo> headers, out int selectable)
        { NativeWrapperPairs.PopulatePicker(Native, ref parameters, out tabs, out headers, out selectable); }
        public MenuItem.ObjectPickerTitleDelegate GetPickerTitleDelegate() { return Native == null ? null : Native.GetPickerTitleDelegate(); }
    }

    internal enum SpellLearning { Study, Starting, NativeDisabled }

    internal enum SpellCategory { Spell, Charm, Curse, Ritual, Ability, Enchantment }

    internal sealed class SpellEntry
    {
        internal readonly string Id, NativeClass;
        internal readonly int Tier, MotiveIndex;
        internal readonly SpellCategory Category;
        internal readonly SpellLearning Learning;
        internal readonly float Cost;

        internal SpellEntry(string id, int tier, SpellCategory category, SpellLearning learning, string nativeClass, int motiveIndex, float cost)
        {
            Id = id; Tier = tier; Category = category; Learning = learning; NativeClass = nativeClass; MotiveIndex = motiveIndex; Cost = cost;
        }
    }

    internal static class SpellCatalog
    {
        internal const int LegendaryTier = 5;
        internal const float ConjureAppleCost = 6f;
        internal static readonly SpellEntry[] Entries = Create();
        private static readonly Dictionary<string, SpellEntry> ById = Index(Entries);

        private static SpellEntry[] Create()
        {
            List<SpellEntry> entries = new List<SpellEntry>();
            Add(entries, "good_luck", 0, SpellCategory.Charm, SpellLearning.Study, "CastGoodLuckCharm", 30f);
            Add(entries, "love", 2, SpellCategory.Charm, SpellLearning.Study, "CastLoveCharm", 48f);
            Add(entries, "sunlight", 3, SpellCategory.Charm, SpellLearning.Study, "CastSunlightCharm", 72f);
            Add(entries, "pestilence", 3, SpellCategory.Curse, SpellLearning.Study, "CastPestilenceCurse", 88f);
            Add(entries, "fire_blast", 0, SpellCategory.Spell, SpellLearning.Starting, "CastFireBlast", 12f);
            Add(entries, "ice_blast", 0, SpellCategory.Spell, SpellLearning.Starting, "CastIceBlast", 16f);
            Add(entries, "toadification", 2, SpellCategory.Curse, SpellLearning.Study, "CastToadify", 52f);
            Add(entries, "haunting", 2, SpellCategory.Curse, SpellLearning.Study, "CastHauntingCurse", 62f);
            Add(entries, "upgrade", 1, SpellCategory.Spell, SpellLearning.Study, "MagicallyUpgrade", 30f);
            Add(entries, "conversion", 1, SpellCategory.Ritual, SpellLearning.Study, "CastConvert", 45f);
            Add(entries, "restoration", 4, SpellCategory.Ritual, SpellLearning.Study, "CastRestoration", 100f);
            Add(entries, "reanimation", 4, SpellCategory.Ritual, SpellLearning.Study, "CastReanimate", 110f);
            string[] motives = { "bladder", "hunger", "energy", "hygiene", "fun", "social" };
            float[] charmCosts = { 30f, 34f, 0f, 30f, 0f, 0f };
            float[] curseCosts = { 36f, 40f, 0f, 36f, 0f, 0f };
            for (int i = 0; i < motives.Length; i++)
            {
                SpellLearning learning = i == 0 || i == 1 || i == 3 ? SpellLearning.Study : SpellLearning.NativeDisabled;
                string motive = motives[i];
                entries.Add(new SpellEntry("charm_" + motive, 2, SpellCategory.Charm, learning, "CastMotiveCharm", i, charmCosts[i]));
                entries.Add(new SpellEntry("curse_" + motive, 3, SpellCategory.Curse, learning, "CastMotiveCurse", i, curseCosts[i]));
            }
            return entries.ToArray();
        }

        private static void Add(List<SpellEntry> entries, string id, int tier, SpellCategory category, SpellLearning learning,
            string nativeClass, float cost)
        {
            entries.Add(new SpellEntry(id, tier, category, learning, nativeClass, -1, cost));
        }

        internal static SpellEntry Find(string id)
        {
            SpellEntry entry;
            return id != null && ById.TryGetValue(id, out entry) ? entry : null;
        }

        private static Dictionary<string, SpellEntry> Index(SpellEntry[] entries)
        {
            Dictionary<string, SpellEntry> result = new Dictionary<string, SpellEntry>(StringComparer.Ordinal);
            foreach (SpellEntry entry in entries) result.Add(entry.Id, entry);
            return result;
        }

        internal static bool CheatUnlockable(SpellEntry entry)
        {
            return entry != null && entry.Learning != SpellLearning.NativeDisabled && entry.Tier >= 0
                && entry.Tier < LegendaryTier;
        }

        internal static bool InnateDiscoverable(SpellEntry entry, int highestTier, bool known, bool castable)
        {
            return entry != null && castable && entry.Learning != SpellLearning.NativeDisabled && !known && entry.Tier >= 0
                && entry.Tier < LegendaryTier && entry.Tier <= highestTier;
        }

        internal static bool Discoverable(SpellEntry entry, int highestTier, bool known)
        {
            return entry != null && entry.Learning == SpellLearning.Study && !known && entry.Tier >= 0
                && entry.Tier < LegendaryTier && entry.Tier <= highestTier;
        }
    }

    internal static class SpellKnowledge
    {
        internal static event Action<ulong> Changed;

        internal static SpellKnowledgeSkill Read(SimDescription sim, bool create)
        {
            if (sim == null || sim.SkillManager == null) return null;
            SpellKnowledgeSkill data = sim.SkillManager.GetElement(SpellKnowledgeSkill.KnowledgeGuid) as SpellKnowledgeSkill;
            if (data == null && create)
            {
                SpellKnowledgeRegistration.Register();
                sim.SkillManager.AddElement(SpellKnowledgeSkill.KnowledgeGuid);
                data = sim.SkillManager.GetElement(SpellKnowledgeSkill.KnowledgeGuid) as SpellKnowledgeSkill;
                if (data != null) EnchantmentEffects.InitializeNewStudyRecord(sim, data);
            }
            return data;
        }

        internal static void EnsureStarting(Sim actor)
        {
            if (!CastingContext.IsWitch(actor)) return;
            SpellKnowledgeSkill data = Read(actor.SimDescription, true);
            if (data == null) return;
            foreach (SpellEntry entry in SpellCatalog.Entries)
                if (entry.Learning == SpellLearning.Starting) data.Learn(entry.Id);
        }

        internal static bool Knows(Sim actor, SpellEntry entry)
        {
            if (actor == null || entry == null || entry.Learning == SpellLearning.NativeDisabled) return false;
            if (entry.Learning == SpellLearning.Starting) EnsureStarting(actor);
            SpellKnowledgeSkill data = Read(actor.SimDescription, false);
            return data != null && data.Knows(entry.Id);
        }

        internal static List<SpellEntry> Eligible(Sim actor)
        {
            List<SpellEntry> eligible = new List<SpellEntry>();
            if (MagicCasters.IsInnateCaster(actor))
            {
                int highest = MagicCasters.ReadRules(actor).HighestTier;
                SpellKnowledgeSkill known = Read(actor.SimDescription, false);
                foreach (SpellEntry entry in SpellCatalog.Entries)
                    if (SpellCatalog.InnateDiscoverable(entry, highest, known != null && known.Knows(entry.Id), SpellKnowledgeGates.InnateCastable(entry)))
                        eligible.Add(entry);
                return eligible;
            }
            if (!CastingContext.IsWitch(actor)) return eligible;
            EnsureStarting(actor);
            Rank rank;
            PerkProgressSource.Witch.ReadGameplay(actor.SimDescription, out rank);
            SpellKnowledgeSkill data = Read(actor.SimDescription, false);
            foreach (SpellEntry entry in SpellCatalog.Entries)
                if (SpellCatalog.Discoverable(entry, (int)rank, data != null && data.Knows(entry.Id))) eligible.Add(entry);
            return eligible;
        }

        internal static bool Learn(Sim actor, SpellEntry entry)
        {
            if (actor == null || entry == null) return false;
            SpellKnowledgeSkill data = Read(actor.SimDescription, true);
            if (data == null || !data.Learn(entry.Id)) return false;
            RaiseChanged(actor);
            return true;
        }

        internal static int UnlockAllOrdinary(Sim actor)
        {
            if (MagicCasters.IsInnateCaster(actor))
            {
                SpellKnowledgeSkill record = Read(actor.SimDescription, true);
                if (record == null) return -1;
                int count = 0;
                int highest = MagicCasters.ReadRules(actor).HighestLearnableTier;
                foreach (SpellEntry entry in SpellCatalog.Entries)
                    if (SpellCatalog.InnateDiscoverable(entry, highest, record.Knows(entry.Id),
                        SpellKnowledgeGates.InnateCastable(entry)) && record.Learn(entry.Id)) count++;
                RaiseChanged(actor);
                return count;
            }
            if (!CastingContext.IsWitch(actor)) return -1;
            EnsureStarting(actor);
            SpellKnowledgeSkill data = Read(actor.SimDescription, true);
            int learned = data == null ? -1 : data.LearnAllOrdinary();
            if (learned >= 0) RaiseChanged(actor);
            return learned;
        }

        internal static void RaiseChanged(Sim actor)
        {
            Action<ulong> handler = Changed;
            if (handler != null)
            {
                try { handler(actor.SimDescription.SimDescriptionId); }
                catch (ResetException) { throw; }
                catch (Exception error) { JournalBootstrap.ReportOnce("Refreshing learned magic in the Journal", error); }
            }
        }

        internal static void Notify(Sim actor, string key, params object[] args)
        {
            actor.ShowTNSIfSelectable(JournalText.Format(key, args),
                StyledNotification.NotificationStyle.kGameMessagePositive, actor.ObjectId);
        }

        internal static string Name(SpellEntry entry) { return JournalText.Get("Arcana.Spell." + entry.Id + ".Name"); }
        internal static string Description(SpellEntry entry) { return JournalText.Get("Arcana.Spell." + entry.Id + ".Description"); }

        private static string Describe(SpellPowerQuote quote, SpellEntry entry, float cost)
        {
            string description = Description(entry);
            string key = entry.Id == "ice_blast" ? "Arcana.Spell.IceOtherTargets"
                : entry.Id == "sunlight" ? "Arcana.Spell.SunlightOtherTargets" : null;
            if (key == null) return description;
            float variant = quote.NativeVariant(entry);
            if (Math.Abs(variant - cost) < 0.005f) return description;
            return description + "\n\n" + JournalText.Format(key, variant.ToString("0.##", CultureInfo.CurrentCulture));
        }

        internal static void Populate(GrimoirePage page, SimIdentity identity)
        {
            Sim actor = identity == null || identity.Description == null ? null : identity.Description.CreatedSim;
            EnsureStarting(actor);
            SpellKnowledgeSkill data = Read(identity == null ? null : identity.Description, false);
            List<GrimoireEntry>[] categories = new List<GrimoireEntry>[GrimoirePage.CategoryCount];
            for (int i = 0; i < categories.Length; i++) categories[i] = new List<GrimoireEntry>();
            try
            {
                SpellPowerQuote quote = new SpellPowerQuote(actor);
                foreach (SpellEntry entry in SpellCatalog.Entries)
                {
                    if (data == null || !data.Knows(entry.Id) || entry.Learning == SpellLearning.NativeDisabled
                        || entry.Category == SpellCategory.Ability) continue;
                    float cost = quote.For(entry);
                    categories[(int)entry.Category].Add(new GrimoireEntry(entry.Id, Name(entry), OverviewProviders.GetRomanNumeral(entry.Tier + 1), entry.Tier,
                        cost, Describe(quote, entry, cost)));
                }
                categories[(int)SpellCategory.Ability] = InnateAbilities.Entries(identity, quote);
                categories[(int)SpellCategory.Enchantment] = EnchantmentCatalog.Entries(identity);
            }
            finally
            {
                page.SetAllEntries(categories);
            }
        }
    }

    [Persistable]
    public sealed class SpellKnowledgeSkill : Skill
    {
        internal const SkillNames KnowledgeGuid = (SkillNames)0xA9C4B6E1;
        private const uint VersionKey = 0xAC510001;
        private const uint SpellsKey = 0xAC510002;
        private const uint EnchantmentsKey = 0xAC510003;
        private const uint FairyPowerKey = 0xAC510010;
        private const uint FairyExhaustKey = 0xAC510011;
        private const uint FairyTimersKey = 0xAC510014;
        private const uint FairyBottlesKey = 0xAC510015;
        private const uint FairyBondsKey = 0xAC510016;
        private const uint FairyRefundStartKey = 0xAC510017;
        private const uint FairyRefundTotalKey = 0xAC510018;
        private const uint FairyValuesKey = 0xAC510019;
        private const uint EnchantSlotsKey = 0xAC51001A;
        private const uint EnchantCarriedKey = 0xAC51001B;
        private const uint EnchantReleasedKey = 0xAC51001C;
        private const uint WitchPerksKey = 0xAC51001D;
        private const uint FairyPerksKey = 0xAC51001E;
        private const uint WitchPerkHistoryKey = 0xAC51001F;
        private const uint FairyPerkHistoryKey = 0xAC510020;
        private const uint QuickStudyKey = 0xAC510021;
        private const int EnchantTextLimit = 400;
        private int version = 1;
        private List<string> known = new List<string>();
        private List<string> enchantments = new List<string>();
        private float fairyPower = float.NaN;
        private long fairyExhaustEnds;
        private List<string> fairyTimers = new List<string>();
        [Persistable(false)] private bool missingFairyTimers;
        private List<string> fairyBottles = new List<string>();
        private List<string> fairyBonds = new List<string>();
        private long fairyRefundStart;
        private float fairyRefundTotal;
        private List<string> fairyValues = new List<string>();
        private List<string> enchantSlots = new List<string>();
        private List<string> enchantCarried = new List<string>();
        private List<string> enchantReleased = new List<string>();

        [Persistable(false)] private int missingEnchantTravelFields;
        // Null denotes a pre-02A save, not a zero-point ledger.
        private List<int> witchPerks;
        private List<int> fairyPerks;
        private List<int> witchPerkHistory;
        private List<int> fairyPerkHistory;

        // Quick Study ownership: 0 is legacy, 1 known, 2 ambiguous, and 3 awaiting reconciliation
        // after old travel import.
        private int quickStudyStatus;
        private List<ulong> quickStudyOwned;
        private List<ulong> quickStudyExcluded;

        internal int QuickStudyStatus { get { return quickStudyStatus; } set { quickStudyStatus = value; } }
        internal List<ulong> QuickStudyOwned
        { get { if (quickStudyOwned == null) quickStudyOwned = new List<ulong>(); return quickStudyOwned; } }
        internal List<ulong> QuickStudyExcluded
        { get { if (quickStudyExcluded == null) quickStudyExcluded = new List<ulong>(); return quickStudyExcluded; } }

        private static List<ulong> CopyStudy(List<ulong> source)
        { return source == null ? null : new List<ulong>(source); }

        private ulong[] ExportStudyOwnership()
        {
            List<ulong> record = new List<ulong>();
            record.Add((ulong)quickStudyStatus);
            record.Add((ulong)QuickStudyOwned.Count);
            record.AddRange(QuickStudyOwned);
            record.AddRange(QuickStudyExcluded);
            return record.ToArray();
        }

        private void ImportStudyOwnership(IPropertyStreamReader reader)
        {
            quickStudyOwned = null;
            quickStudyExcluded = null;
            ulong[] record;
            if (!reader.ReadUint64(QuickStudyKey, out record) || record == null)
            {
                quickStudyStatus = 3;
                return;
            }
            if (record.Length < 2 || record[0] < 1UL || record[0] > 3UL || record[1] > (ulong)(record.Length - 2))
            {
                quickStudyStatus = 2;
                return;
            }
            quickStudyStatus = (int)record[0];
            int end = 2 + (int)record[1];
            for (int i = 2; i < record.Length; i++)
            {
                List<ulong> list = i < end && record[i] <= ushort.MaxValue ? QuickStudyOwned : QuickStudyExcluded;
                if (!list.Contains(record[i])) list.Add(record[i]);
            }
            foreach (ulong guid in QuickStudyExcluded) QuickStudyOwned.Remove(guid);
            if (quickStudyStatus != 1) QuickStudyOwned.Clear();
        }

        internal List<int> GetPerkData(OccultTypes occult)
        {
            return occult == OccultTypes.Witch ? witchPerks : fairyPerks;
        }

        internal void SetPerkData(OccultTypes occult, List<int> data)
        {
            if (occult == OccultTypes.Witch) witchPerks = data;
            else fairyPerks = data;
        }

        public override void MergeTravelData(Skill skill)
        {
            base.MergeTravelData(skill);
            SpellKnowledgeSkill incoming = skill as SpellKnowledgeSkill;
            if (incoming == null) return;

            if (incoming.Value(GrimoireSupply.GrantedKey) > 0f)
                SetValue(GrimoireSupply.GrantedKey, 1f);
            witchPerks = PerkSnapshots.Arriving(witchPerks, incoming.witchPerks, WitchProgressStore.Ledger,
                ref witchPerkHistory, incoming.witchPerkHistory);
            fairyPerks = PerkSnapshots.Arriving(fairyPerks, incoming.fairyPerks, FairyProgressStore.Ledger,
                ref fairyPerkHistory, incoming.fairyPerkHistory);

            if (incoming.version == 1)
            {
                if (!incoming.missingFairyTimers)
                    foreach (FairyAbility aura in FairyAbilityCatalog.All)
                        if (aura.Upkeep.Active) SetTimer(FairyAuras.TimerPrefix + aura.Id, incoming.Timer(FairyAuras.TimerPrefix + aura.Id));
                if (!incoming.missingFairyTimers)
                    foreach (string key in EnchantmentTuning.TravelTimers) SetTimer(key, incoming.Timer(key));
                if ((incoming.missingEnchantTravelFields & 1) == 0) enchantSlots = new List<string>(incoming.EnchantmentSlots);
                if ((incoming.missingEnchantTravelFields & 2) == 0) enchantCarried = new List<string>(incoming.EnchantmentCarried);
                if ((incoming.missingEnchantTravelFields & 4) == 0) enchantReleased = new List<string>(incoming.EnchantmentReleased);
            }

            bool uncertain = quickStudyStatus == 2 || QuickStudyOwned.Count > 0 || QuickStudyExcluded.Count > 0;
            quickStudyStatus = incoming.quickStudyStatus == 0 ? 3 : incoming.quickStudyStatus;
            quickStudyOwned = CopyStudy(incoming.quickStudyOwned);
            quickStudyExcluded = CopyStudy(incoming.quickStudyExcluded);
            if (quickStudyStatus == 3 && (uncertain || EnchantmentEffects.HasStudySnapshot(incoming))) quickStudyStatus = 2;
        }

        internal float FairyPower { get { return fairyPower; } set { fairyPower = float.IsInfinity(value) ? float.NaN : value; } }
        internal long FairyExhaustEnds { get { return fairyExhaustEnds; } set { fairyExhaustEnds = value; } }
        internal long FairyRefundStart { get { return fairyRefundStart; } set { fairyRefundStart = value; } }
        internal float FairyRefundTotal { get { return fairyRefundTotal; } set { fairyRefundTotal = value; } }
        internal List<string> FairyBottles { get { if (fairyBottles == null) fairyBottles = new List<string>(); return fairyBottles; } }
        internal List<string> FairyBonds { get { if (fairyBonds == null) fairyBonds = new List<string>(); return fairyBonds; } }
        internal List<string> EnchantmentSlots { get { if (enchantSlots == null) enchantSlots = new List<string>(); return enchantSlots; } }
        internal List<string> EnchantmentCarried { get { if (enchantCarried == null) enchantCarried = new List<string>(); return enchantCarried; } }
        internal List<string> EnchantmentReleased { get { if (enchantReleased == null) enchantReleased = new List<string>(); return enchantReleased; } }

        internal long Timer(string key) { return PairValues.ReadLong(fairyTimers, key); }
        internal void SetTimer(string key, long ticks) { fairyTimers = PairValues.Write(fairyTimers, key, ticks == 0 ? null : ticks.ToString(System.Globalization.CultureInfo.InvariantCulture)); }
        internal void PruneTimers(long now) { fairyTimers = PairValues.PruneBefore(fairyTimers, now, FairyAuras.TimerPrefix); }
        internal float Value(string key) { return PairValues.ReadFloat(fairyValues, key); }
        internal void SetValue(string key, float value) { fairyValues = PairValues.Write(fairyValues, key, value == 0f || float.IsNaN(value) ? null : value.ToString("R", System.Globalization.CultureInfo.InvariantCulture)); }

        public SpellKnowledgeSkill() : this(KnowledgeGuid) { }
        public SpellKnowledgeSkill(SkillNames guid) : base(guid) { }

        internal static SpellKnowledgeSkill Prototype()
        {
            SpellKnowledgeSkill skill = new SpellKnowledgeSkill();
            skill.mNonPersistableData = new NonPersistableSkillData();
            skill.mNonPersistableData.Name = "Arcana.SpellKnowledge";
            skill.mNonPersistableData.Description = "Arcana.SpellKnowledge";
            skill.mNonPersistableData.MaxSkillLevel = 1;
            skill.mNonPersistableData.PointsForNextLevel = new int[] { int.MaxValue };
            skill.mNonPersistableData.SkillCategory = SkillCategory.Hidden;
            skill.mNonPersistableData.SkillProductVersion = ProductVersion.BaseGame;
            skill.mNonPersistableData.AvailableAgeSpecies = (CASAGSAvailabilityFlags)ulong.MaxValue;
            return skill;
        }

        public override Skill Clone(SimDescription owner)
        {
            SpellKnowledgeSkill copy = (SpellKnowledgeSkill)base.Clone(owner);
            copy.known = SpellKnowledgeRecord.Normalize(known);
            copy.enchantments = SpellKnowledgeRecord.Normalize(enchantments);
            copy.fairyTimers = new List<string>(fairyTimers ?? new List<string>());
            copy.fairyBottles = new List<string>(FairyBottles);
            copy.fairyBonds = new List<string>(FairyBonds);
            copy.fairyValues = new List<string>(fairyValues ?? new List<string>());
            copy.enchantSlots = new List<string>(EnchantmentSlots);
            copy.enchantCarried = new List<string>(EnchantmentCarried);
            copy.enchantReleased = new List<string>(EnchantmentReleased);
            copy.witchPerks = PerkSnapshots.Copy(witchPerks);
            copy.fairyPerks = PerkSnapshots.Copy(fairyPerks);
            copy.witchPerkHistory = PerkSnapshots.Copy(witchPerkHistory);
            copy.fairyPerkHistory = PerkSnapshots.Copy(fairyPerkHistory);
            copy.quickStudyOwned = CopyStudy(quickStudyOwned);
            copy.quickStudyExcluded = CopyStudy(quickStudyExcluded);
            return copy;
        }

        public override void OnSkillAddition(bool suppressTNS) { }

        public override bool OnLoadFixup()
        {
            known = SpellKnowledgeRecord.Normalize(known);
            enchantments = SpellKnowledgeRecord.Normalize(enchantments);
            if (fairyTimers == null) fairyTimers = new List<string>();
            if (fairyBottles == null) fairyBottles = new List<string>();
            if (fairyBonds == null) fairyBonds = new List<string>();
            if (fairyValues == null) fairyValues = new List<string>();
            if (enchantSlots == null) enchantSlots = new List<string>();
            if (enchantCarried == null) enchantCarried = new List<string>();
            if (enchantReleased == null) enchantReleased = new List<string>();
            if (version < 1) version = 1;
            SkillGainRate = 0f;
            return base.OnLoadFixup();
        }

        internal bool Knows(string id) { return known != null && known.Contains(id); }
        internal bool Learn(string id)
        {
            if (version > 1 || string.IsNullOrEmpty(id) || Knows(id)) return false;
            if (known == null) known = new List<string>();
            known.Add(id);
            return true;
        }

        internal bool KnowsEnchantment(string id) { return enchantments != null && enchantments.Contains(id); }

        internal bool LearnEnchantment(string id)
        {
            if (version > 1 || string.IsNullOrEmpty(id) || KnowsEnchantment(id)) return false;
            if (enchantments == null) enchantments = new List<string>();
            enchantments.Add(id);
            return true;
        }

        internal int LearnAllOrdinary()
        {
            if (version > 1) return -1;
            int learned = 0;
            foreach (SpellEntry entry in SpellCatalog.Entries)
                if (SpellCatalog.CheatUnlockable(entry) && Learn(entry.Id)) learned++;
            return learned;
        }

        public override bool ExportContent(IPropertyStreamWriter writer)
        {
            if (!base.ExportContent(writer)) return false;

            enchantCarried = EnchantmentRuntime.ExportCarried(SkillOwner, enchantCarried);
            EnchantmentEffects.PrepareStudyExport(SkillOwner, this);
            return writer.WriteInt32(VersionKey, version)
                && writer.WriteString(SpellsKey, SpellKnowledgeRecord.Normalize(known).ToArray())
                && writer.WriteString(EnchantmentsKey, SpellKnowledgeRecord.Normalize(enchantments).ToArray())
                && writer.WriteFloat(FairyPowerKey, fairyPower)
                && writer.WriteInt64(FairyExhaustKey, fairyExhaustEnds)
                && writer.WriteString(FairyTimersKey, (fairyTimers ?? new List<string>()).ToArray())
                && writer.WriteString(FairyBottlesKey, FairyBottles.ToArray())
                && writer.WriteString(FairyBondsKey, FairyBonds.ToArray())
                && writer.WriteInt64(FairyRefundStartKey, fairyRefundStart)
                && writer.WriteFloat(FairyRefundTotalKey, fairyRefundTotal)
                && writer.WriteString(FairyValuesKey, (fairyValues ?? new List<string>()).ToArray())
                && writer.WriteString(EnchantSlotsKey, EnchantmentSlots.ToArray())
                && writer.WriteString(EnchantCarriedKey, EnchantmentCarried.ToArray())
                && writer.WriteString(EnchantReleasedKey, EnchantmentReleased.ToArray())
                && PerkSnapshots.Write(writer, WitchPerksKey, witchPerks)
                && PerkSnapshots.Write(writer, FairyPerksKey, fairyPerks)
                && PerkSnapshots.Write(writer, WitchPerkHistoryKey, witchPerkHistory)
                && PerkSnapshots.Write(writer, FairyPerkHistoryKey, fairyPerkHistory)
                && writer.WriteUint64(QuickStudyKey, ExportStudyOwnership());
        }

        public override bool ImportContent(IPropertyStreamReader reader)
        {
            if (!base.ImportContent(reader)) return false;
            reader.ReadInt32(VersionKey, out version, 1);
            if (version < 1) version = 1;
            string[] ids;
            reader.ReadString(SpellsKey, out ids);
            known = SpellKnowledgeRecord.Normalize(ids);
            string[] recipes;
            reader.ReadString(EnchantmentsKey, out recipes);
            enchantments = SpellKnowledgeRecord.Normalize(recipes);
            reader.ReadFloat(FairyPowerKey, out fairyPower, float.NaN);
            if (float.IsInfinity(fairyPower)) fairyPower = float.NaN;
            reader.ReadInt64(FairyExhaustKey, out fairyExhaustEnds, 0);
            string[] incomingTimers;
            missingFairyTimers = !reader.ReadString(FairyTimersKey, out incomingTimers);
            fairyTimers = FilterList(incomingTimers, 160);
            fairyBottles = ReadList(reader, FairyBottlesKey);
            fairyBonds = ReadList(reader, FairyBondsKey);
            reader.ReadInt64(FairyRefundStartKey, out fairyRefundStart, 0);
            reader.ReadFloat(FairyRefundTotalKey, out fairyRefundTotal, 0f);
            fairyValues = ReadList(reader, FairyValuesKey);
            missingEnchantTravelFields = 0;
            enchantSlots = ReadEnchantTravelList(reader, EnchantSlotsKey, 1);
            enchantCarried = ReadEnchantTravelList(reader, EnchantCarriedKey, 2);
            enchantReleased = ReadEnchantTravelList(reader, EnchantReleasedKey, 4);
            witchPerks = PerkSnapshots.Read(reader, WitchPerksKey);
            fairyPerks = PerkSnapshots.Read(reader, FairyPerksKey);
            witchPerkHistory = PerkSnapshots.Read(reader, WitchPerkHistoryKey);
            fairyPerkHistory = PerkSnapshots.Read(reader, FairyPerkHistoryKey);
            ImportStudyOwnership(reader);
            if (quickStudyStatus == 3 && EnchantmentEffects.HasStudySnapshot(this)) quickStudyStatus = 2;
            SkillGainRate = 0f;
            return true;
        }

        private static List<string> ReadList(IPropertyStreamReader reader, uint key)
        {
            return ReadList(reader, key, 160);
        }

        private List<string> ReadEnchantTravelList(IPropertyStreamReader reader, uint key, int mask)
        {
            string[] values;
            if (!reader.ReadString(key, out values)) missingEnchantTravelFields |= mask;
            return FilterList(values, EnchantTextLimit);
        }

        private static List<string> ReadList(IPropertyStreamReader reader, uint key, int limit)
        {
            string[] values;
            reader.ReadString(key, out values);
            return FilterList(values, limit);
        }

        private static List<string> FilterList(string[] values, int limit)
        {
            List<string> result = new List<string>();
            if (values != null) foreach (string value in values) if (!string.IsNullOrEmpty(value) && value.Length <= limit) result.Add(value);
            return result;
        }
    }

    internal sealed class SpellKnowledgeRegistration : SkillManager
    {
        private const string Message = "Arcana.Magic.ProficiencyIncreased";
        private static Skill.NonPersistableSkillData originalData;
        private static string description;
        private static string[] originalMessages, messages;
        private static Skill.NonPersistableSkillData fairyData;
        private static string fairyDescription;
        private static bool fairyOriginalAlwaysDisplay, fairyChangedAlwaysDisplay;
        private static string[] fairyOriginalMessages, fairyMessages;

        internal static void Restore()
        {
            if (fairyData != null)
            {
                if (fairyData.Description == String.Empty) fairyData.Description = fairyDescription;
                if (fairyChangedAlwaysDisplay && fairyData.AlwaysDisplayLevelUpTns)
                    fairyData.AlwaysDisplayLevelUpTns = fairyOriginalAlwaysDisplay;
                fairyChangedAlwaysDisplay = false;
                if (fairyData.LevelUpStrings == fairyMessages) fairyData.LevelUpStrings = fairyOriginalMessages;
                fairyData = null;
                fairyOriginalMessages = fairyMessages = null;
            }
            if (originalData == null) return;
            if (originalData.Description == Message) originalData.Description = description;
            if (originalData.LevelUpStrings == messages) originalData.LevelUpStrings = originalMessages;
            originalData = null;
            originalMessages = messages = null;
        }
        internal static void Register()
        {
            Skill fairy = SkillManager.GetStaticSkill(SkillNames.FairyMagic);
            Skill.NonPersistableSkillData fairyPrototype = fairy == null ? null : fairy.NonPersistableData;
            if (fairyPrototype != null && fairyData != fairyPrototype)
            {
                fairyData = fairyPrototype;
                fairyDescription = fairyData.Description;
                fairyOriginalMessages = fairyData.LevelUpStrings;
                // Empty descriptions and level-up strings suppress native skill notifications without
                // changing progression.
                fairyMessages = new string[Math.Max(fairyData.MaxSkillLevel + 1,
                    fairyOriginalMessages == null ? 0 : fairyOriginalMessages.Length)];
                for (int i = 0; i < fairyMessages.Length; i++) fairyMessages[i] = String.Empty;
                fairyData.LevelUpStrings = fairyMessages;
                fairyData.Description = String.Empty;
                fairyOriginalAlwaysDisplay = fairyData.AlwaysDisplayLevelUpTns;
                // Use EA's empty-message handling if another mod exposes Fairy Magic.
                fairyChangedAlwaysDisplay = !fairyOriginalAlwaysDisplay
                    && (fairyData.SkillCategory & (SkillCategory.Hidden | SkillCategory.HiddenWithSkillProgress)) == 0;
                if (fairyChangedAlwaysDisplay) fairyData.AlwaysDisplayLevelUpTns = true;
            }
            Skill casting = SkillManager.GetStaticSkill(SkillNames.Spellcasting);
            Skill.NonPersistableSkillData data = casting == null ? null : casting.NonPersistableData;
            if (data != null && originalData == null)
            {
                originalData = data;
                description = data.Description;
                originalMessages = data.LevelUpStrings;
                if (originalMessages != null)
                {
                    messages = (string[])originalMessages.Clone();
                    for (int i = 1; i < messages.Length; i++)
                        if (!string.IsNullOrEmpty(messages[i])) messages[i] = Message;
                    data.LevelUpStrings = messages;
                }
                data.Description = Message;
            }
            Skill existing;
            if (sDictionary.TryGetValue((ulong)SpellKnowledgeSkill.KnowledgeGuid, out existing))
            {
                if (!(existing is SpellKnowledgeSkill)) throw new InvalidOperationException("Arcana Spell Knowledge skill ID collision.");
                return;
            }
            sDictionary.Add((ulong)SpellKnowledgeSkill.KnowledgeGuid, SpellKnowledgeSkill.Prototype());
            sSkillEnumValues.AddNewEnumValue("ArcanaSpellKnowledge", SpellKnowledgeSkill.KnowledgeGuid);
        }
    }

    internal static class PairValues
    {
        internal static string Read(List<string> pairs, string key)
        {
            if (pairs == null || string.IsNullOrEmpty(key)) return null;
            string prefix = key + "=";
            foreach (string pair in pairs) if (pair != null && pair.StartsWith(prefix, StringComparison.Ordinal)) return pair.Substring(prefix.Length);
            return null;
        }

        internal static long ReadLong(List<string> pairs, string key)
        {
            long value;
            string text = Read(pairs, key);
            return text != null && long.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out value) ? value : 0L;
        }

        internal static float ReadFloat(List<string> pairs, string key)
        {
            float value;
            string text = Read(pairs, key);
            return text != null && float.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value) ? value : 0f;
        }

        internal static List<string> Write(List<string> pairs, string key, string value)
        {
            string prefix = key + "=";
            if (value == null && pairs != null)
            {
                bool changed = false;
                foreach (string pair in pairs)
                    if (pair == null || pair.StartsWith(prefix, StringComparison.Ordinal)) { changed = true; break; }
                if (!changed) return pairs;
            }
            List<string> result = new List<string>(pairs == null ? 1 : pairs.Count);
            if (pairs != null) foreach (string pair in pairs) if (pair != null && !pair.StartsWith(prefix, StringComparison.Ordinal)) result.Add(pair);
            if (value != null) result.Add(prefix + value);
            return result;
        }

        internal static List<string> PruneBefore(List<string> pairs, long now, string recurringPrefix)
        {
            if (pairs == null) return new List<string>();
            List<string> result = null;
            for (int i = 0; i < pairs.Count; i++)
            {
                string pair = pairs[i];
                int split = pair == null ? -1 : pair.IndexOf('=');
                long value;

                bool expired = split > 0 && !pair.StartsWith(recurringPrefix, StringComparison.Ordinal)
                    && !pair.StartsWith(EnchantedGrove.EndsKey + "=", StringComparison.Ordinal)
                    && !pair.StartsWith(HealthWard.Prefix, StringComparison.Ordinal)
                    && long.TryParse(pair.Substring(split + 1), System.Globalization.NumberStyles.Integer,
                    System.Globalization.CultureInfo.InvariantCulture, out value) && value <= now;
                if (pair == null || expired)
                {
                    if (result == null)
                    {
                        result = new List<string>(pairs.Count);
                        for (int j = 0; j < i; j++) result.Add(pairs[j]);
                    }
                }
                else if (result != null) result.Add(pair);
            }
            return result ?? pairs;
        }
    }

    internal static class SpellKnowledgeRecord
    {
        internal static List<string> Normalize(IEnumerable<string> incoming)
        {
            List<string> result = new List<string>();
            if (incoming != null)
            {
                foreach (string id in incoming)
                {
                    if (string.IsNullOrEmpty(id) || id.Length > 128 || result.Contains(id)) continue;
                    result.Add(id);
                }
            }
            return result;
        }
    }

    internal struct SpellResearchSettings
    {
        internal readonly float IntervalMinutes, DiscoveryChancePercent, ExperienceFraction;
        internal readonly float WitchSpeed, FairySpeed, GenieSpeed;
        internal readonly float WitchMasterBonusPercent, GenieAscendantBonusPercent, WitchingHourBonusPercent;

        internal SpellResearchSettings(float interval, float chance, float experience, float witch, float fairy, float genie,
            float masterBonus, float ascendantBonus, float nightBonus)
        {
            IntervalMinutes = Valid(interval, 30f, 1f, 1440f);
            DiscoveryChancePercent = Valid(chance, 25f, 0.01f, 100f);
            ExperienceFraction = Valid(experience, 0.40f, 0.001f, 1f);
            WitchSpeed = Valid(witch, 1f, 0.01f, 100f);
            FairySpeed = Valid(fairy, 0.5f, 0.01f, 100f);
            GenieSpeed = Valid(genie, 0.5f, 0.01f, 100f);
            WitchMasterBonusPercent = Valid(masterBonus, 10f, 0f, 1000f);
            GenieAscendantBonusPercent = Valid(ascendantBonus, 25f, 0f, 1000f);
            WitchingHourBonusPercent = Valid(nightBonus, 20f, 0f, 1000f);
        }

        private static float Valid(float value, float fallback, float minimum, float maximum)
        {
            return float.IsNaN(value) || float.IsInfinity(value) || value < minimum || value > maximum ? fallback : value;
        }

        internal static bool IsWitchingHour(float hour)
        {
            return hour >= 0f && hour < 4f;
        }

        internal float RankBonusPercent(CastingRules rules)
        {
            if (rules.Caster == CasterKind.Witch && rules.Rank >= Rank.Master) return WitchMasterBonusPercent;
            if (rules.Caster == CasterKind.Genie && rules.Rank >= Rank.Adept) return GenieAscendantBonusPercent;
            return 0f;
        }

        internal float Speed(CastingRules rules, bool night)
        {
            float baseline = rules.Caster == CasterKind.Witch ? WitchSpeed : rules.Caster == CasterKind.Fairy ? FairySpeed : GenieSpeed;
            float perk = rules.Caster == CasterKind.Witch && rules.WitchingHour && night ? 1f + WitchingHourBonusPercent / 100f : 1f;
            return baseline * (1f + RankBonusPercent(rules) / 100f) * perk;
        }
    }

    [Sims3.SimIFace.Persistable]
    internal struct SpellResearchClock
    {
        private float lastElapsed, previousRate, progress;

        internal void Start(float speed, float interval)
        {
            lastElapsed = 0f;
            progress = 0f;
            previousRate = speed / interval;
        }

        internal bool Advance(float elapsed, float speed, float interval)
        {
            if (float.IsNaN(elapsed) || float.IsInfinity(elapsed) || elapsed < lastElapsed) return false;
            progress += (elapsed - lastElapsed) * previousRate;
            lastElapsed = elapsed;
            previousRate = speed / interval;
            if (progress + 0.000001f < 1f) return false;
            progress = Math.Max(0f, progress - (float)Math.Floor(progress + 0.000001f));
            return true;
        }
    }

    internal static class StudyExperienceRules
    {
        internal const float FallbackPointsPerHour = 6f;

        internal static float PerMinute(float nativePracticePointsPerHour, float practiceMultiplier, float researchFraction)
        {
            if (!Positive(nativePracticePointsPerHour) || !Positive(practiceMultiplier) || !Positive(researchFraction))
                return FallbackPointsPerHour / 60f;
            float rate = nativePracticePointsPerHour / 60f * practiceMultiplier * researchFraction;
            return Positive(rate) ? rate : FallbackPointsPerHour / 60f;
        }

        private static bool Positive(float value) { return value > 0f && !float.IsNaN(value) && !float.IsInfinity(value); }
    }

    internal sealed class SpellStudyTrack
    {
        internal readonly OccultTypes Occult;
        internal readonly SkillNames Skill;

        internal SpellStudyTrack(OccultTypes occult, SkillNames skill)
        {
            Occult = occult;
            Skill = skill;
        }
    }

    internal static class SpellStudy
    {
        internal static SpellResearchSettings Settings
        {
            get { return new SpellResearchSettings(JournalBootstrap.kStudyResearchIntervalMinutes,
                JournalBootstrap.kStudyDiscoveryChancePercent, JournalBootstrap.kStudyExperienceFraction,
                JournalBootstrap.kStudyWitchSpeed, JournalBootstrap.kStudyFairySpeed, JournalBootstrap.kStudyGenieSpeed,
                JournalBootstrap.kStudyWitchMasterBonusPercent, JournalBootstrap.kStudyGenieAscendantBonusPercent,
                JournalBootstrap.kStudyWitchingHourBonusPercent); }
        }

        internal static float Speed(Sim actor, SpellResearchSettings settings)
        {
            return settings.Speed(CastingContext.ReadCapacityRules(actor), SpellResearchSettings.IsWitchingHour(SimClock.Hours24)) *
                GenieBlessings.ResearchFactor(actor);
        }

        internal static string RankUnlockText(string key)
        {
            if (key == "Arcana.Witch.Rank.Unlock.4")
                return JournalText.Format("Arcana.Witch.Rank.Unlock.4", PercentText.Format(Settings.WitchMasterBonusPercent, false));
            if (key == "Arcana.Genie.Rank.Unlock.3")
                return JournalText.Format("Arcana.Genie.Rank.Unlock.3", PercentText.Format(Settings.GenieAscendantBonusPercent, false));
            return JournalText.Get(key);
        }

        internal static float SkillPointsPerSimMinute(Sim actor)
        {
            InteractionObjectPair pair = new InteractionObjectPair((Sims3.Gameplay.Interactions.InteractionDefinition)MagicWand.PracticeSpellCasting.Singleton, actor);
            if (pair.Tuning != null && pair.Tuning.mTradeoff != null)
                foreach (CommodityChange output in pair.Tuning.mTradeoff.mOutputs)
                    if (output.Commodity == CommodityKind.SkillSpellcasting)
                        return StudyExperienceRules.PerMinute(output.mActualValue, CastingRules.PracticeExperience, Settings.ExperienceFraction);

            return StudyExperienceRules.PerMinute(0f, CastingRules.PracticeExperience, Settings.ExperienceFraction);
        }

        private static readonly SpellStudyTrack[] Tracks =
        {
            new SpellStudyTrack(OccultTypes.Witch, SkillNames.Spellcasting),
            new SpellStudyTrack(OccultTypes.Fairy, SkillNames.FairyMagic),
            new SpellStudyTrack(OccultTypes.Genie, GenieMagicSkill.GenieGuid)
        };

        internal static SpellStudyTrack TrackFor(Sim sim)
        {
            if (sim == null || sim.OccultManager == null)
            {
                return null;
            }

            for (int i = 0; i < Tracks.Length; i++)
            {
                if (sim.OccultManager.HasOccultType(Tracks[i].Occult))
                {
                    return Tracks[i];
                }
            }
            return null;
        }
    }

    internal static class SpellStudyStations
    {
        internal static void Install(AlchemyStation station)
        {
            if (station == null || station.HasBeenDestroyed) return;
            try
            {
                bool open = false, study = false, research = false;
                foreach (InteractionObjectPair pair in station.Interactions)
                {
                    if (pair.InteractionDefinition == null) continue;
                    Type type = pair.InteractionDefinition.GetType();
                    if (type == OpenGrimoire.Singleton.GetType()) open = true;
                    else if (type == StudySpells.Singleton.GetType()) study = true;
                    else if (type == ResearchEnchantments.Singleton.GetType()) research = true;
                }
                if (!open) station.AddInteraction(OpenGrimoire.Singleton, true);
                if (!study) station.AddInteraction(StudySpells.Singleton, true);
                if (!research) station.AddInteraction(ResearchEnchantments.Singleton, true);
            }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.ReportOnce("Adding research to a Magic Table", error); }
        }
    }

    public class StudySpells : Interaction<Sim, AlchemyStation>
    {
        public override ThumbnailKey GetIconKey() { return OccultActionIcons.Thumbnail(Actor); }
        private const uint BenchSlot = 824351309U;
        private const uint PageOffEvent = 101;
        private const uint PageOnEvent = 102;

        private const BindingFlags Methods = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly MethodInfo StartCandles = typeof(AlchemyStation).GetMethod("StartLitCandlesVFX", Methods);
        private static readonly MethodInfo StopCandles = typeof(AlchemyStation).GetMethod("StopLitCandlesVFX", Methods);
        private static readonly MethodInfo Extinguish = typeof(AlchemyStation).GetMethod("FireOneShotCandleExtinguishVFX", Methods);

        public static readonly InteractionDefinition Singleton = new Definition();

        [Persistable(false)]
        private Skill studied;
        [Persistable(false)] private SpellResearchSession session;
        private bool discovered;

        [Persistable(false)] private GrimoireReadingSession reading;
        [Persistable(false)] private bool readingStarted;

        protected virtual bool OpensGrimoire { get { return false; } }
        protected virtual bool ResearchesEnchantments { get { return false; } }

        private string NoEligibleKey { get { return ResearchesEnchantments ? "Arcana.EnchantmentResearch.NoEligible" : "Arcana.Study.NoEligible"; } }

        private bool HasEligibleResearch()
        {
            return ResearchesEnchantments ? EnchantmentKnowledge.Eligible(Actor).Count > 0 : SpellKnowledge.Eligible(Actor).Count > 0;
        }

        protected override bool Run()
        {
            if (Actor == null || Target == null || Target.HasBeenDestroyed) return false;
            SpellStudyTrack track = ResearchesEnchantments
                ? (EnchantmentKnowledge.CanResearch(Actor) ? new SpellStudyTrack(OccultTypes.Fairy, SkillNames.FairyMagic) : null)
                : SpellStudy.TrackFor(Actor);
            if (track == null)
            {
                return false;
            }

            if (!OpensGrimoire && !HasEligibleResearch())
            {
                SpellKnowledge.Notify(Actor, NoEligibleKey);
                return false;
            }
            if (!OpensGrimoire)
            {
                if (track.Occult == OccultTypes.Genie) GenieMagicRegistration.Register();
                Actor.SkillManager.AddElement(track.Skill);
                studied = Actor.SkillManager.GetElement(track.Skill);
                if (studied == null) return false;
            }
            if (!Actor.RouteToSlot(Target, (Slot)BenchSlot) || Target.HasBeenDestroyed || !MagicCasters.IsCaster(Actor)) return false;
            if (!OpensGrimoire && !HasEligibleResearch()) { SpellKnowledge.Notify(Actor, NoEligibleKey); return false; }

            StandardEntry();
            try
            {
                AcquireStateMachine("AlchemyStation");
                SetActor("x", Actor);
                SetActor("alchemyStation", Target);
                SetParameter("ProductVersion", ProductVersion.EP7);
                EnterState("x", "EnterAlchemyBench");
                AddPersistentScriptEventHandler(PageOffEvent, HidePage);
                AddPersistentScriptEventHandler(PageOnEvent, ShowPage);
                Candles(StartCandles);
                AnimateSim("ResearchingAlchemy");
                if (OpensGrimoire)
                {
                    reading = new GrimoireReadingSession(Actor);
                    readingStarted = false;
                }
                else BeginStudy();
                bool finished = DoLoop(ExitReason.Default & ~ExitReason.MaxSkillPointsReached, new InsideLoopFunction(StudyLoop), mCurrentStateMachine);
                bool readCompleted = reading != null && reading.ClosedByMenu;
                EndReading();
                EndStudy();
                if (Target != null && !Target.HasBeenDestroyed && Actor != null && !Actor.HasBeenDestroyed)
                    AnimateSim(!OpensGrimoire && discovered ? "DiscoveryNewRecipe" : "ExitResearch");
                Candles(StopCandles);
                Candles(Extinguish);
                return OpensGrimoire ? readCompleted : finished;
            }
            finally
            {
                try { EndReading(); }
                finally { try { EndStudy(); } finally { StandardExit(); } }
            }
        }

        public override void Cleanup()
        {
            try
            {
                try { EndReading(); } finally { EndStudy(); }
                if (Target != null && !Target.HasBeenDestroyed)
                {
                    Candles(StopCandles);
                }
            }
            finally
            {
                base.Cleanup();
            }
        }

        private void Candles(MethodInfo effect)
        {
            if (effect != null && Target != null && !Target.HasBeenDestroyed)
            {
                effect.Invoke(Target, null);
            }
        }

        private void BeginStudy(){ session=new SpellResearchSession(Actor,ResearchesEnchantments);session.Begin(); }

        private void EndStudy(){if(session!=null)session.End();}

        private void EndReading()
        {
            GrimoireReadingSession current = reading;
            reading = null;
            if (current != null) current.Dispose();
        }

        private void StudyLoop(StateMachineClient client, LoopData loop)
        {
            if (reading != null)
            {
                if (Actor == null || Actor.HasBeenDestroyed) return;
                if (!MagicCasters.IsCaster(Actor) || Target == null || Target.HasBeenDestroyed || Actor.HasExitReason(ExitReason.Default & ~ExitReason.MaxSkillPointsReached))
                { Actor.AddExitReason(ExitReason.Finished); return; }
                if (!readingStarted)
                {
                    readingStarted = true;
                    GrimoireReadingSession current = reading;
                    current.Closed = delegate
                    {
                        JournalBootstrap.RunLater(delegate
                        {
                            if (reading == current && Actor != null && !Actor.HasBeenDestroyed)
                                Actor.AddExitReason(ExitReason.Finished);
                        });
                    };
                    JournalBootstrap.BeginGrimoireReading(current);
                }
                if (!reading.Active) Actor.AddExitReason(ExitReason.Finished);
                return;
            }
            if (session != null && !session.Advance(loop.mLifeTime))
            { discovered = session.Discovered; Actor.AddExitReason(ExitReason.Finished); }
        }

        private void HidePage(StateMachineClient client, IEvent evt)
        {
            Target.SetGeometryState("pageOff");
        }

        private void ShowPage(StateMachineClient client, IEvent evt)
        {
            Target.SetGeometryState("pageOn");
        }

        public sealed class Definition : InteractionDefinition<Sim, AlchemyStation, StudySpells>, Sims3.Gameplay.Interactions.IHasTraitIcon, Sims3.Gameplay.Interactions.IHasMenuPathIcon
        {
            public Sims3.SimIFace.ResourceKey GetTraitIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }
            public Sims3.SimIFace.ResourceKey GetPathIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }

            protected override string GetInteractionName(Sim actor, AlchemyStation target, InteractionObjectPair pair)
            {
                return JournalText.Get("Arcana.Station.StudySpells");
            }

            protected override bool Test(Sim actor, AlchemyStation target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            {
                if (autonomous || SpellStudy.TrackFor(actor) == null) return false;
                if (SpellKnowledge.Eligible(actor).Count == 0)
                {
                    tooltip = delegate { return JournalText.Get("Arcana.Study.NoEligible"); };
                    return false;
                }
                return true;
            }
        }
    }

    internal sealed class SpellResearchSession
    {
        private static readonly SpellStudyTrack FairyStudy = new SpellStudyTrack(Sims3.UI.Hud.OccultTypes.Fairy, SkillNames.FairyMagic);
        private readonly Sim Actor;
        private readonly bool ResearchesEnchantments;
        private SkillNames studySkill;
        private float appliedRate;
        private object studyMeter;
        private bool discovered, discoverySoundPlayed;
        private SpellResearchClock research;
        private static readonly MethodInfo ShowMeter = typeof(SkillManager).GetMethod("ShowSkillMeter", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new Type[] { typeof(Skill), typeof(bool) }, null);
        private static readonly MethodInfo HideMeter = typeof(SkillManager).GetMethod("HideSkillMeter", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
        internal bool Discovered
        {
            get
            {
                return discovered;
            }
        }

        internal static bool HasEligible(Sim actor, bool enchantments)
        {
            if (actor == null) return false;
            if (enchantments) return EnchantmentKnowledge.Eligible(actor).Count > 0;
            return SpellStudy.TrackFor(actor) != null && SpellKnowledge.Eligible(actor).Count > 0;
        }

        internal SpellResearchSession(Sim actor, bool enchantments)
        {
            Actor = actor;
            ResearchesEnchantments = enchantments;
        }

        internal void Begin()
        {
            SpellStudyTrack track = ResearchesEnchantments ? FairyStudy : SpellStudy.TrackFor(Actor);
            if (track == null)
                throw new InvalidOperationException();
            studySkill = track.Skill;
            if (track.Occult == Sims3.UI.Hud.OccultTypes.Genie)
                GenieMagicRegistration.Register();
            BeginStudy();
            SpellResearchSettings settings = SpellStudy.Settings;
            research.Start(SpellStudy.Speed(Actor, settings), settings.IntervalMinutes);
        }

        internal void End()
        {
            EndStudy();
            if (ResearchesEnchantments && discovered && !discoverySoundPlayed && Actor != null && Actor.IsSelectable)
            {
                discoverySoundPlayed = true;
                JournalSounds.Play(JournalSounds.Purchase);
            }
        }

        internal bool Advance(float elapsed)
        {
            if (discovered)
                return false;
            List<EnchantmentRecipe> enchantments = ResearchesEnchantments ? EnchantmentKnowledge.Eligible(Actor) : null;
            List<SpellEntry> spells = !ResearchesEnchantments && SpellStudy.TrackFor(Actor) != null ? SpellKnowledge.Eligible(Actor) : null;
            if (ResearchesEnchantments ? enchantments.Count == 0 : spells == null || spells.Count == 0)
                return false;
            TryDiscovery(elapsed, enchantments, spells);
            return !discovered;
        }

        private void BeginStudy()
        {
            Skill skill = Actor.SkillManager.AddElement(studySkill);
            if (skill == null) return;
            appliedRate = SpellStudy.SkillPointsPerSimMinute(Actor);
            skill.StartSkillGain(appliedRate);
            if (studySkill != SkillNames.FairyMagic)
                return;
            // Only hidden skills without progress need a manual meter.
            if (skill.IsHiddenSkill() && !skill.IsHiddenWithSkillProgress && ShowMeter != null && HideMeter != null)
            {
                object previousMeter = Actor.SkillManager.SkillMeter;
                ShowMeter.Invoke(Actor.SkillManager, new object[] { skill, false });
                if (!object.ReferenceEquals(previousMeter, Actor.SkillManager.SkillMeter))
                    studyMeter = Actor.SkillManager.SkillMeter;
            }
        }

        private void EndStudy()
        {
            if (appliedRate <= 0f)
            {
                return;
            }

            float rate = appliedRate;
            appliedRate = 0f;
            object meter = studyMeter;
            studyMeter = null;
            if (Actor != null && Actor.SkillManager != null)
            {
                Actor.SkillManager.StopSkillGain(studySkill, rate);
                if (meter != null && object.ReferenceEquals(meter, Actor.SkillManager.SkillMeter))
                    HideMeter.Invoke(Actor.SkillManager, null);
            }
        }

        private void TryDiscovery(float elapsed, List<EnchantmentRecipe> enchantments, List<SpellEntry> spells)
        {
            SpellResearchSettings settings = SpellStudy.Settings;
            if (!research.Advance(elapsed, SpellStudy.Speed(Actor, settings), settings.IntervalMinutes))
                return;
            if (!RandomUtil.RandomChance(settings.DiscoveryChancePercent))
                return;
            bool learned;
            if (ResearchesEnchantments)
            {
                EnchantmentRecipe recipe = RandomUtil.GetRandomObjectFromList(enchantments);
                learned = EnchantmentKnowledge.Learn(Actor, recipe);
            }
            else
            {
                SpellEntry spell = RandomUtil.GetRandomObjectFromList(spells);
                learned = SpellKnowledge.Learn(Actor, spell);
            }

            if (!learned)
            {
                SpellKnowledge.Notify(Actor, ResearchesEnchantments ? "Arcana.EnchantmentResearch.CannotSave" : "Arcana.Study.CannotSave");
                Actor.AddExitReason(ExitReason.Finished);
                return;
            }

            discovered = true;
            SpellKnowledge.Notify(Actor, ResearchesEnchantments ? "Arcana.EnchantmentResearch.Discovered" : "Arcana.Study.Discovered", Actor.FullName);
            Actor.AddExitReason(ExitReason.Finished);
        }
    }
}
