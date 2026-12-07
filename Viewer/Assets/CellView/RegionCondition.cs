using UnityEngine;

namespace CellView
{
    /// <summary>Inputs for judging one organ region; every field comes from the kernel (see <see cref="Chronicle"/> sampling,
    /// which names the fields it reads).</summary>
    public struct RegionInputs
    {
        public int Population;       // resident cells: World.CPool / 3 = region and the type has design cells here (TypeBudget.Place)
        public int Design;           // design residents: sum of TypeBudget.Place counts for this compartment
        public float MeanWellbeing;  // mean Wellbeing.OfCell over residents (World.Inv, BodyPermille, PoolSig[Damage], CDamage)
        public float DistressedShare;// share of residents whose mood is Distressed
        public float UneasyShare;    // share of residents whose mood is Uneasy
        public Need Worst;           // the need most often worst among residents that are not content (None if all content)
        public float WorstShare;     // share of residents with that worst need below comfort 0.3
        public float Damage;         // tissue pool Sig.Damage (World.PoolSig) against the residents' IntegrityCrit, 0..1+
        public float CrowdRatio;     // tissue pool Sig.Crowding now / at tick 0 (1 = as designed); 1 when unknown
        public float Activity;       // share of residents that acted in the last hour (Observer.LastTick)
        public float MinTypeRatio;   // lowest residents / design over the region's resident types (a lost cell kind = 0); negative = unknown
    }

    public enum RegionLabel : byte { Thriving = 0, Crowded = 1, Strained = 2, Declining = 3, Failing = 4, Barren = 5 }

    /// <summary>The judged condition of a region (drives the living landscape and the organ face).</summary>
    public struct RegionState
    {
        public float Vitality;       // 0 barren .. 1 thriving
        public float Crowding;       // 0 .. 1 swelling and extra growth
        public float Damage;         // 0 .. 1 necrotic patches
        public float Activity;       // 0 .. 1 how much it moves and glows
        public RegionLabel Label;
        public WellbeingResult Face; // the organ face's mood (same vocabulary as the creatures)
    }

    /// <summary>Plain functions from region and organism inputs to a condition (D5). No kernel access here: tests feed
    /// constructed inputs.</summary>
    public static class RegionCondition
    {
        public static RegionState Judge(in RegionInputs x)
        {
            var s = new RegionState();
            float popR = x.Design > 0 ? x.Population / (float)x.Design : (x.Population > 0 ? 1f : 0f);
            float dmg = Mathf.Clamp01(x.Damage);
            s.Damage = dmg;
            s.Activity = Mathf.Clamp01(x.Activity);
            if (x.Population <= 0)
            {
                s.Vitality = 0f; s.Crowding = 0f; s.Activity = 0f; s.Label = RegionLabel.Barren;
                s.Face = FaceOf(Mood.Distressed, -0.9f, x.Worst == Need.None ? Need.Nutrition : x.Worst, 1f);
                return s;
            }
            float wbTerm = Mathf.Clamp01((x.MeanWellbeing + 0.25f) / 1.25f);
            // population: the whole region against its design, and the scarcest resident kind (a region whose heart muscle or
            // neurons are gone has lost its function even if the supporting cells remain)
            float minT = x.MinTypeRatio < 0f ? 1f : Mathf.Clamp01(x.MinTypeRatio);
            float popTerm = Mathf.Pow(Mathf.Clamp01(popR), 0.8f) * (0.4f + 0.6f * minT);
            s.Vitality = Mathf.Clamp01(popTerm * (0.35f + 0.65f * wbTerm) * (1f - 0.6f * dmg) * (0.8f + 0.2f * s.Activity)
                                       * (1f - 0.5f * Mathf.Clamp01(x.DistressedShare)));
            float crowdPop = Mathf.Clamp01((popR - 1.05f) / 0.8f);
            float crowdSig = Mathf.Clamp01((x.CrowdRatio - 1.3f) / 1.5f);
            s.Crowding = Mathf.Max(crowdPop, crowdSig);

            Mood mood;
            if (x.DistressedShare >= 0.25f || s.Vitality < 0.3f || minT <= 0f) mood = Mood.Distressed;
            else if (x.DistressedShare >= 0.05f || x.UneasyShare >= 0.25f || s.Vitality < 0.6f || x.MeanWellbeing < Wellbeing.UneasyBelow) mood = Mood.Uneasy;
            else mood = Mood.Content;

            if (s.Vitality < 0.3f || minT <= 0f) s.Label = RegionLabel.Failing;
            else if (s.Vitality < 0.6f) s.Label = popR < 0.75f ? RegionLabel.Declining : RegionLabel.Strained;
            else if (s.Crowding > 0.25f) s.Label = RegionLabel.Crowded;
            else s.Label = mood == Mood.Content ? RegionLabel.Thriving : RegionLabel.Strained;

            float m = Mathf.Clamp(2f * s.Vitality - 1f, -1f, 1f);
            float sev = x.Worst != Need.None ? Mathf.Clamp01(x.WorstShare * 2f) : 0f;
            s.Face = FaceOf(mood, m, x.Worst, sev);
            return s;
        }

        /// <summary>A wellbeing judgement for a face: wellbeing m adjusted to agree with the mood, worst need with a severity.</summary>
        public static WellbeingResult FaceOf(Mood mood, float m, Need worst, float sev)
        {
            float U = Wellbeing.UneasyBelow;
            if (mood == Mood.Distressed) m = Mathf.Min(m, -0.15f);
            else if (mood == Mood.Uneasy) m = Mathf.Clamp(m, 0.02f, U - 0.05f);
            else m = Mathf.Max(m, U + 0.1f);
            var r = new WellbeingResult { Energy = 1, Oxygen = 1, Nutrition = 1, Hydration = 1, Waste = 1, Integrity = 1, DamageTerm = 1, Mood = mood, Wellbeing = m };
            if (worst != Need.None && (mood != Mood.Content || sev > 0.2f))
            {
                // comfort of the worst need: as low as the face's wellbeing, lower with how widespread the shortage is
                float c = Mathf.Min(m, 0.5f - 1.2f * Mathf.Clamp01(sev));
                switch (worst)
                {
                    case Need.Energy: r.Energy = c; break; case Need.Oxygen: r.Oxygen = c; break; case Need.Nutrition: r.Nutrition = c; break;
                    case Need.Hydration: r.Hydration = c; break; case Need.Waste: r.Waste = c; break; case Need.Integrity: r.Integrity = c; break;
                }
                r.Worst = worst; r.WorstComfort = c;
            }
            else { r.Worst = Need.None; r.WorstComfort = 1f; }
            return r;
        }

        public static string LabelText(RegionLabel l, bool alien)
        {
            switch (l)
            {
                case RegionLabel.Thriving: return alien ? "lush and humming" : "thriving";
                case RegionLabel.Crowded: return alien ? "swollen, overgrown" : "crowded (above design)";
                case RegionLabel.Strained: return alien ? "uneasy" : "strained";
                case RegionLabel.Declining: return alien ? "withering" : "declining";
                case RegionLabel.Failing: return alien ? "dying" : "failing";
                default: return alien ? "barren waste" : "barren (no residents)";
            }
        }
    }

    /// <summary>Organism-level inputs (all kernel values, read by <see cref="Chronicle"/>): ratios in permille of the tick-0 value.</summary>
    public struct OrganismInputs
    {
        public bool Dead;
        public int HeartPermille;    // World.CountRole(Pump) / Count0Role(Pump)
        public int NeuronPermille;   // World.CountRole(Neuron) / Count0Role(Neuron)
        public int FatPermille;      // stored fat (cells Inv[StoredFat] + pools) / tick 0
        public int GlucosePermille;  // arterial blood glucose concentration / tick 0
        public int O2Permille;       // arterial blood O2 concentration / tick 0
        public int WaterPermille;    // body water (cells + pools) / tick 0
    }

    /// <summary>Organism mood: the worst of a few whole-body comforts. Viewer interpretation (not kernel thresholds):
    /// heart and neurons critical at half their starting number, fat reserve at a tenth, arterial glucose at 30 %,
    /// arterial oxygen at half, body water at 90 % of the start.</summary>
    public static class OrganismCondition
    {
        public static WellbeingResult Judge(in OrganismInputs x, out string worstText)
        {
            if (x.Dead) { worstText = "dead"; return RegionCondition.FaceOf(Mood.Distressed, -1f, Need.Energy, 1f); }
            float heart = Wellbeing.Low(x.HeartPermille, 500, 1000);
            float neur = Wellbeing.Low(x.NeuronPermille, 500, 1000);
            float fat = Wellbeing.Low(x.FatPermille, 100, 700);
            float glc = Wellbeing.Low(x.GlucosePermille, 300, 800);
            float o2 = Wellbeing.Low(x.O2Permille, 500, 850);
            float wat = Wellbeing.Low(x.WaterPermille, 900, 970);
            float m = 1f; Need worst = Need.None; string wt = "nothing lacking";
            void Take(float c, Need n, string t) { if (c < m) { m = c; worst = n; wt = t; } }
            Take(heart, Need.Integrity, "heart muscle dying"); Take(neur, Need.Integrity, "neurons dying");
            Take(fat, Need.Nutrition, "fat reserve running out"); Take(glc, Need.Nutrition, "blood glucose low");
            Take(o2, Need.Oxygen, "blood oxygen low"); Take(wat, Need.Hydration, "body water low");
            worstText = wt;
            var mood = m < 0f ? Mood.Distressed : m < Wellbeing.UneasyBelow ? Mood.Uneasy : Mood.Content;
            return RegionCondition.FaceOf(mood, m, worst, Mathf.Clamp01(1f - m));
        }
    }
}
