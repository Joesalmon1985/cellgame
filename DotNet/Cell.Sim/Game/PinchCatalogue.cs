using System.Collections.Generic;

namespace Cell.Sim.Game
{
    /// <summary>K2: the laboratory catalogue (docs/cellular/pinch_points.json) compiled into the kernel for the live detector
    /// and the checkpoint options. Thresholds are K1's (indicator, healthy range, early warning, critical); miracle
    /// classifications are K2's counterfactuals (`cell-run lab --miracles`). PinchCatalogueTests keeps this table and the JSON
    /// in step. Plus the organ that speaks and its message, true to the detected condition.</summary>
    public static class PinchCatalogue
    {
        public struct MiracleClass
        {
            public string Id, Class;
            /// <summary>Endangered checkpoints on which the life was saved, of those tried (no intervention: see the JSON).</summary>
            public int Survived, Of;
            /// <summary>Beneficial or partly beneficial in the laboratory (the options a decision draws 1 to 3 from).</summary>
            public bool Helps => Class == "beneficial" || Class == "partial";
        }

        public sealed class Entry
        {
            public string Id; public Indicator Indicator; public bool Falls;
            public long HealthyLo, HealthyHi, Warn, Critical; public bool HasCritical;
            /// <summary>The organ that speaks (compartment id); for infections the most infected organ at the decision.</summary>
            public int Comp; public bool RegionIsMostInfected;
            public string MessageKey, Message;
            public MiracleClass[] Miracles = new MiracleClass[0];
            /// <summary>K4: the best-classified helper (JSON "best_miracle"): of the beneficial miracles (else partial), the one
            /// with the strongest campaign what-if evidence (lives saved, then neurons kept, against doing nothing), then the most
            /// laboratory checkpoints saved. A decision always offers it when it is valid and affordable in principle. Null: none.</summary>
            public string Best;
            public long HealthyEdge => Falls ? HealthyLo : HealthyHi;
        }

        /// <summary>Triples: miracle id, classification, "survived/of".</summary>
        static MiracleClass[] M(params string[] t)
        {
            var a = new MiracleClass[t.Length / 3];
            for (int k = 0; k < a.Length; k++)
            {
                var so = t[3 * k + 2].Split('/');
                a[k] = new MiracleClass { Id = t[3 * k], Class = t[3 * k + 1], Survived = int.Parse(so[0]), Of = int.Parse(so[1]) };
            }
            return a;
        }

        const string B = "beneficial", P = "partial", I = "ineffective", X = "harmful";

        public static readonly Entry[] All =
        {
            new Entry { Id = "maternal_o2", Indicator = Indicator.ArtO2, Falls = true, HealthyLo = 20105, HealthyHi = 24180, Warn = 18095, Critical = 13701, HasCritical = true,
                Comp = Budget.CEmbryoOuter, MessageKey = "maternal_o2", Message = "The mother's blood is bringing too little air.", Miracles = M("blood_air", "ineffective", "0/4", "blood_air_strong", "ineffective", "1/4", "brain_air", "ineffective", "1/4", "brain_air_day", "beneficial", "2/4", "breath_long", "ineffective", "0/4", "vigour_brain", "ineffective", "0/4", "heal_brain", "ineffective", "0/4", "sugar_big", "ineffective", "0/4"), Best = "brain_air_day" },
            new Entry { Id = "maternal_fuel", Indicator = Indicator.ArtGlucose, Falls = true, HealthyLo = 13110, HealthyHi = 14242, Warn = 11799, Critical = 1157, HasCritical = true,
                Comp = Budget.CEmbryoOuter, MessageKey = "maternal_fuel", Message = "The mother's blood is bringing too little food.", Miracles = M("sugar", "ineffective", "0/4", "sugar_big", "ineffective", "0/4", "amino_big", "ineffective", "0/4", "fat_big", "ineffective", "0/4", "vigour_heart", "ineffective", "0/4", "insulin", "ineffective", "0/4", "blood_air", "ineffective", "0/4") },
            new Entry { Id = "birth_air", Indicator = Indicator.ArtO2, Falls = true, HealthyLo = 21810, HealthyHi = 73217, Warn = 19629, Critical = 25348, HasCritical = true,
                Comp = Budget.CLung, MessageKey = "birth_air", Message = "The first breaths will come from thin air.", Miracles = M("breath", "ineffective", "2/8", "breath_long", "ineffective", "2/8", "breath_day", "ineffective", "2/8", "breath_2d", "ineffective", "2/8", "brain_air_2d", "partial", "2/8", "blood_air", "ineffective", "2/8", "blood_air_strong", "ineffective", "2/8", "brain_air", "ineffective", "2/8", "drive", "ineffective", "2/8", "vigour_brain", "ineffective", "2/8", "epo", "ineffective", "2/8"), Best = "brain_air_2d" },
            new Entry { Id = "hunger_child", Indicator = Indicator.FatFullPermille, Falls = true, HealthyLo = 798, HealthyHi = 805, Warn = 719, Critical = 58, HasCritical = true,
                Comp = Budget.CFat, MessageKey = "hunger", Message = "Our food reserves are falling fast.", Miracles = M("sugar", "ineffective", "1/4", "sugar_big", "beneficial", "4/4", "fat_big", "ineffective", "0/4", "fat_huge", "ineffective", "1/4", "amino_big", "ineffective", "0/4", "insulin", "ineffective", "1/4", "water", "ineffective", "1/4", "vigour_brain", "beneficial", "2/4"), Best = "sugar_big" },
            new Entry { Id = "malnutrition_child", Indicator = Indicator.FatFullPermille, Falls = true, HealthyLo = 798, HealthyHi = 808, Warn = 719, Critical = 49, HasCritical = true,
                Comp = Budget.CGut, MessageKey = "malnutrition", Message = "Too little food is coming in, and the reserves are draining.", Miracles = M("sugar_big", "ineffective", "0/4", "fat_big", "ineffective", "0/4", "fat_huge", "beneficial", "2/4", "amino_big", "ineffective", "0/4", "insulin", "ineffective", "0/4", "water", "ineffective", "0/4"), Best = "fat_huge" },
            new Entry { Id = "dehydration_child", Indicator = Indicator.BodyWater, Falls = true, HealthyLo = 159970410, HealthyHi = 172444433, Warn = 143973369,
                Comp = Budget.CKidney, MessageKey = "dehydration", Message = "The body is drying out.", Miracles = M() },
            new Entry { Id = "infection_child", Indicator = Indicator.Pathogen, Falls = false, HealthyLo = 0, HealthyHi = 0, Warn = 1000, Critical = 516436, HasCritical = true,
                Comp = Budget.CSkin, RegionIsMostInfected = true, MessageKey = "infection", Message = "Invaders are spreading through the body.", Miracles = M("purge", "beneficial", "2/4", "purge_big", "beneficial", "4/4", "heal_skin", "beneficial", "2/4", "vigour_heart", "beneficial", "2/4", "cleanse_kidney", "ineffective", "0/4", "breath_long", "ineffective", "0/4"), Best = "purge_big" },
            new Entry { Id = "hunger_adult", Indicator = Indicator.FatFullPermille, Falls = true, HealthyLo = 803, HealthyHi = 809, Warn = 723, Critical = 50, HasCritical = true,
                Comp = Budget.CFat, MessageKey = "hunger", Message = "Our food reserves are falling fast.", Miracles = M("sugar", "ineffective", "1/4", "sugar_big", "beneficial", "4/4", "fat_big", "ineffective", "1/4", "fat_huge", "ineffective", "0/4", "amino_big", "ineffective", "0/4", "insulin", "ineffective", "0/4", "water", "ineffective", "0/4", "vigour_brain", "beneficial", "2/4"), Best = "sugar_big" },
            new Entry { Id = "dehydration_adult", Indicator = Indicator.BodyWater, Falls = true, HealthyLo = 160216684, HealthyHi = 171835755, Warn = 144195016,
                Comp = Budget.CKidney, MessageKey = "dehydration", Message = "The body is drying out.", Miracles = M() },
            new Entry { Id = "low_air_adult", Indicator = Indicator.ArtO2, Falls = true, HealthyLo = 66040, HealthyHi = 71958, Warn = 59436, Critical = 28521, HasCritical = true,
                Comp = Budget.CLung, MessageKey = "low_air", Message = "The lungs cannot find enough air.", Miracles = M("breath", "ineffective", "0/4", "breath_long", "ineffective", "1/4", "breath_day", "beneficial", "4/4", "breath_day_strong", "beneficial", "4/4", "blood_air", "ineffective", "0/4", "brain_air", "ineffective", "1/4", "brain_air_day", "beneficial", "4/4", "drive", "ineffective", "0/4", "epo", "ineffective", "0/4", "vigour_brain", "ineffective", "0/4"), Best = "brain_air_day" },
            new Entry { Id = "blood_loss_adult", Indicator = Indicator.RedCells, Falls = true, HealthyLo = 454, HealthyHi = 672, Warn = 409, Critical = 19, HasCritical = true,
                Comp = Budget.CMarrow, MessageKey = "blood_loss", Message = "Much blood has been lost.", Miracles = M() },
            new Entry { Id = "infection_adult", Indicator = Indicator.Pathogen, Falls = false, HealthyLo = 0, HealthyHi = 0, Warn = 1000, Critical = 528712, HasCritical = true,
                Comp = Budget.CSkin, RegionIsMostInfected = true, MessageKey = "infection", Message = "Invaders are spreading through the body.", Miracles = M("purge", "beneficial", "2/4", "purge_big", "beneficial", "4/4", "heal_skin", "ineffective", "0/4", "vigour_heart", "beneficial", "2/4", "cleanse_kidney", "ineffective", "0/4", "breath_long", "ineffective", "0/4"), Best = "purge_big" },
            new Entry { Id = "kidney_loss_adult", Indicator = Indicator.VenUrea, Falls = false, HealthyLo = 896, HealthyHi = 7325, Warn = 8057, Critical = 24227, HasCritical = true,
                Comp = Budget.CKidney, MessageKey = "kidney", Message = "The kidneys are failing to clear the waste.", Miracles = M() },
            // K4: follow-up pinch points (GAMEPLAY.md section 6, K4)
            new Entry { Id = "gut_overload", Indicator = Indicator.GutCells, Falls = true, HealthyLo = 25, HealthyHi = 37, Warn = 14, Critical = 0, HasCritical = true,
                Comp = Budget.CGut, MessageKey = "gut_overload", Message = "The gut lining is wearing away faster than it can renew itself.", Miracles = M("amino_big", "beneficial", "4/5", "sugar_big", "ineffective", "0/5", "water", "ineffective", "0/5", "insulin", "ineffective", "0/5", "fat_big", "ineffective", "0/5"), Best = "amino_big" },
            new Entry { Id = "low_sugar", Indicator = Indicator.ArtGlucose, Falls = true, HealthyLo = 5211, HealthyHi = 94867, Warn = 4500, Critical = 1000, HasCritical = true,
                Comp = Budget.CBrain, MessageKey = "low_sugar", Message = "The blood is running out of sugar, and the brain is starving.", Miracles = M("sugar_big", "beneficial", "4/4", "sugar", "beneficial", "4/4", "insulin", "ineffective", "2/4", "amino_big", "harmful", "1/4"), Best = "sugar_big" },
            new Entry { Id = "air_demand", Indicator = Indicator.ArtO2, Falls = true, HealthyLo = 66040, HealthyHi = 71958, Warn = 59436, Critical = 28521, HasCritical = true,
                Comp = Budget.CLung, MessageKey = "air_demand", Message = "The creatures are using up the air faster than the lungs can bring it in.", Miracles = M("breath_day_strong", "ineffective", "1/4", "brain_air_day", "ineffective", "1/4", "drive", "ineffective", "0/4", "blood_air_strong", "ineffective", "0/4", "sugar_big", "ineffective", "0/4") },
            new Entry { Id = "exertion_adult", Indicator = Indicator.ArtGlucose, Falls = true, HealthyLo = 6944, HealthyHi = 33565, Warn = 6250,
                Comp = Budget.CMuscle, MessageKey = "exertion", Message = "The muscles are burning through the sugar.", Miracles = M() },
        };

        public static Entry Find(string id)
        {
            foreach (var e in All) if (e.Id == id) return e;
            return null;
        }

        /// <summary>The laboratory's classification of a miracle at a pinch point ("beneficial", "partial", "ineffective",
        /// "harmful"), or null when it was not evaluated there.</summary>
        public static string ClassOf(string pinch, string miracle)
        {
            var e = Find(pinch); if (e == null) return null;
            foreach (var m in e.Miracles) if (m.Id == miracle) return m.Class;
            return null;
        }
    }
}
