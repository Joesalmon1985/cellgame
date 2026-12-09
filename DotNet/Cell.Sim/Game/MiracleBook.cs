using System;

namespace Cell.Sim.Game
{
    /// <summary>K2: one checkpoint miracle. Each is an existing power (GameSession.Resolve) with a fixed target, magnitude and
    /// duration, so a decision option needs no aiming (C3). The command is built from the live state when the decision is
    /// raised (only Purge looks at the state: the organ with the highest pathogen load).</summary>
    public sealed class MiracleDef
    {
        public string Id, Name, Effect;
        public Power Power;
        public int Comp, Param, Magnitude, Hours;
        /// <summary>True when the target is chosen from the state at the decision (Purge: the most infected organ).</summary>
        public bool MostInfected;

        public Command Build(World w)
        {
            int comp = Comp;
            if (MostInfected)
            {
                long most = -1;
                for (int l = 0; l < w.NC; l++)
                {
                    long x = w.Pathogen[3 * l] + w.Pathogen[3 * l + 1];
                    if (x > most) { most = x; comp = w.Comps[l].Id; }
                }
            }
            return new Command { Power = Power, Comp = comp, Param = Param, Value = Magnitude, Hours = Hours };
        }
    }

    /// <summary>K2 (GAMEPLAY.md section 3-E): the checkpoint miracles, evaluated by `cell-run lab --miracles` on K1's
    /// endangered checkpoints (docs/cellular/pinch_points.json, section "miracles" of each pinch point). Nothing here adds
    /// physiology: matter through Iface.Divine, ATP as AtpDivine, signals through Inspire, pathogens removed by Smite.</summary>
    public static class MiracleBook
    {
        public static readonly MiracleDef[] All =
        {
            new MiracleDef { Id = "breath", Name = "Breath", Effect = "A puff of oxygen into the lungs' blood.", Power = Power.Oxygenate, Comp = Budget.CLung },
            new MiracleDef { Id = "breath_long", Name = "Breath of the Sky", Effect = "Oxygen pours into the lungs' blood for twelve hours.", Power = Power.Oxygenate, Comp = Budget.CLung, Hours = 12 },
            new MiracleDef { Id = "breath_day", Name = "Breath of the Sky, a whole day", Effect = "Oxygen pours into the lungs' blood for a day.", Power = Power.Oxygenate, Comp = Budget.CLung, Hours = 24 },
            new MiracleDef { Id = "breath_day_strong", Name = "Strong Breath of the Sky", Effect = "Twice the oxygen pours into the lungs' blood for a day.", Power = Power.Oxygenate, Comp = Budget.CLung, Magnitude = 2, Hours = 24 },
            new MiracleDef { Id = "blood_air", Name = "Living Air", Effect = "Oxygen pours into the arteries for twelve hours.", Power = Power.Oxygenate, Comp = Budget.CArterial, Hours = 12 },
            new MiracleDef { Id = "blood_air_strong", Name = "Living Air, strong", Effect = "Three times the oxygen into the arteries for twelve hours.", Power = Power.Oxygenate, Comp = Budget.CArterial, Magnitude = 3, Hours = 12 },
            new MiracleDef { Id = "brain_air", Name = "Clear Mind", Effect = "Oxygen pours into the brain for twelve hours.", Power = Power.Oxygenate, Comp = Budget.CBrain, Hours = 12 },
            new MiracleDef { Id = "brain_air_day", Name = "Clear Mind, a whole day", Effect = "Oxygen pours into the brain for a day.", Power = Power.Oxygenate, Comp = Budget.CBrain, Hours = 24 },
            new MiracleDef { Id = "breath_2d", Name = "Breath of the Sky, two days", Effect = "Oxygen pours into the lungs' blood for two days.", Power = Power.Oxygenate, Comp = Budget.CLung, Hours = 48 },
            new MiracleDef { Id = "brain_air_2d", Name = "Clear Mind, two days", Effect = "Oxygen pours into the brain for two days.", Power = Power.Oxygenate, Comp = Budget.CBrain, Hours = 48 },
            new MiracleDef { Id = "sugar", Name = "Honey", Effect = "A third of a day's sugar into the gut.", Power = Power.Nourish, Comp = Budget.CGut, Param = S.Glucose },
            new MiracleDef { Id = "sugar_big", Name = "Great Honey", Effect = "A day's sugar into the gut.", Power = Power.Nourish, Comp = Budget.CGut, Param = S.Glucose, Magnitude = 3 },
            new MiracleDef { Id = "fat_big", Name = "Rich Oil", Effect = "A day's fat into the gut.", Power = Power.Nourish, Comp = Budget.CGut, Param = S.FattyAcid, Magnitude = 3 },
            new MiracleDef { Id = "fat_huge", Name = "Great Rich Oil", Effect = "Two days' fat into the gut.", Power = Power.Nourish, Comp = Budget.CGut, Param = S.FattyAcid, Magnitude = 6 },
            new MiracleDef { Id = "amino_big", Name = "Builder's Bread", Effect = "A day's protein into the gut.", Power = Power.Nourish, Comp = Budget.CGut, Param = S.AminoAcid, Magnitude = 3 },
            new MiracleDef { Id = "water", Name = "Spring", Effect = "Water into the gut.", Power = Power.Hydrate, Comp = Budget.CGut },
            new MiracleDef { Id = "purge", Name = "Purge", Effect = "Destroys half the invaders in the most infected organ.", Power = Power.Smite, Param = 1, MostInfected = true },
            new MiracleDef { Id = "purge_big", Name = "Great Purge", Effect = "Destroys three times as many invaders in the most infected organ.", Power = Power.Smite, Param = 1, Magnitude = 3, MostInfected = true },
            new MiracleDef { Id = "heal_skin", Name = "Mend the Skin", Effect = "Heals the damaged creatures of the skin.", Power = Power.Heal, Comp = Budget.CSkin },
            new MiracleDef { Id = "heal_brain", Name = "Mend the Brain", Effect = "Heals the damaged creatures of the brain.", Power = Power.Heal, Comp = Budget.CBrain },
            new MiracleDef { Id = "vigour_brain", Name = "Spark the Brain", Effect = "Two hours of energy for every brain creature.", Power = Power.Energise, Comp = Budget.CBrain },
            new MiracleDef { Id = "vigour_heart", Name = "Spark the Heart", Effect = "Two hours of energy for every heart creature.", Power = Power.Energise, Comp = Budget.CHeart },
            new MiracleDef { Id = "cleanse_kidney", Name = "Wash the Kidneys", Effect = "Removes the waste around the kidneys.", Power = Power.Cleanse, Comp = Budget.CKidney },
            new MiracleDef { Id = "epo", Name = "Call for Blood", Effect = "Signals the marrow to make red blood cells.", Power = Power.Inspire, Comp = Budget.CMarrow, Param = Sig.Epo },
            new MiracleDef { Id = "drive", Name = "Deep Breaths", Effect = "Signals the lungs to breathe harder.", Power = Power.Inspire, Comp = Budget.CLung, Param = Sig.NeuralDrive },
            new MiracleDef { Id = "insulin", Name = "Store the Sugar", Effect = "Signals the liver to store sugar.", Power = Power.Inspire, Comp = Budget.CLiver, Param = Sig.Insulin },
        };

        public static MiracleDef Find(string id)
        {
            foreach (var m in All) if (m.Id == id) return m;
            return null;
        }

        public static int IndexOf(string id)
        {
            for (int k = 0; k < All.Length; k++) if (All[k].Id == id) return k;
            return -1;
        }
    }
}
