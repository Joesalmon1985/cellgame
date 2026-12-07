namespace Cell.Sim.Scenarios
{
    /// <summary>LC19 adult challenges for fixture "life" (id 4), each on S09 (gestation, birth, the Life diet) with one challenge
    /// from Budget.LifeChallengeDay (C), then the normal diet again; 60 days after C to show recovery. Every event before C is
    /// S09's, so each continues an S09 checkpoint saved at day C or earlier.
    /// S10 hunger: no food for 3 days (water continues; as S02). S11 malnutrition: 30 days at 40 % of the diet.
    /// S12 dehydration: no water for 2 days (food continues; as S03). S13 infection: pathogen load 50,000 in the Skin tissue
    /// (as S06). S14 injury: 5 skin cells killed, 20 % of all blood lost, Skin breached (Damage 5,000; as S05).
    /// S15 combined: the injury and the infection at C, no food for 3 days and no water for 2 days from C.</summary>
    public abstract class LifeChallenge : IScenario
    {
        public const int AfterDays = 60, HungerDays = 3, MalnutritionDays = 30, MalnutritionFoodPermille = 400, DryDays = 2;
        public abstract string Name { get; }
        protected abstract void Challenge(ScenarioBuilder b, int c);
        public void Define(ScenarioBuilder b)
        {
            b.Name = Name; b.Days = Budget.LifeChallengeDay + AfterDays;
            LifePlan.GestationAndBirth(b);
            Challenge(b, Budget.LifeChallengeDay);
        }
        protected static void Hunger(ScenarioBuilder b, int c) { LifePlan.Food(b, Budget.LifeBirthDay, c, 1000); LifePlan.Food(b, c + HungerDays, 0, 1000); }
        protected static void Thirst(ScenarioBuilder b, int c) { LifePlan.Water(b, Budget.LifeBirthDay, c, 1000); LifePlan.Water(b, c + DryDays, 0, 1000); }
        protected static void Eat(ScenarioBuilder b) => LifePlan.Food(b, Budget.LifeBirthDay, 0, 1000);
        protected static void Drink(ScenarioBuilder b) => LifePlan.Water(b, Budget.LifeBirthDay, 0, 1000);
        protected static void Infect(ScenarioBuilder b, int c) => b.Pathogen(c * Budget.TicksPerDay + S06Infection.InfectTick, Budget.CSkin, S06Infection.Load);
        protected static void Injure(ScenarioBuilder b, int c)
        {
            int t = c * Budget.TicksPerDay + S05Bleeding.InjuryTick;
            b.Removal(t, Budget.TSkin, Budget.CSkin, S05Bleeding.SkinCellsKilled);
            b.Injury(t, Budget.CSkin, 0, S05Bleeding.BloodPermille, S05Bleeding.Damage);
        }
    }

    [Scenario(10)] public sealed class S10LifeHunger : LifeChallenge { public override string Name => "S10 Life hunger"; protected override void Challenge(ScenarioBuilder b, int c) { Hunger(b, c); Drink(b); } }
    [Scenario(11)] public sealed class S11LifeMalnutrition : LifeChallenge
    {
        public override string Name => "S11 Life malnutrition";
        protected override void Challenge(ScenarioBuilder b, int c)
        {
            LifePlan.Food(b, Budget.LifeBirthDay, c, 1000); LifePlan.Food(b, c, c + MalnutritionDays, MalnutritionFoodPermille); LifePlan.Food(b, c + MalnutritionDays, 0, 1000);
            Drink(b);
        }
    }
    [Scenario(12)] public sealed class S12LifeDehydration : LifeChallenge { public override string Name => "S12 Life dehydration"; protected override void Challenge(ScenarioBuilder b, int c) { Eat(b); Thirst(b, c); } }
    [Scenario(13)] public sealed class S13LifeInfection : LifeChallenge { public override string Name => "S13 Life infection"; protected override void Challenge(ScenarioBuilder b, int c) { Eat(b); Drink(b); Infect(b, c); } }
    [Scenario(14)] public sealed class S14LifeInjury : LifeChallenge { public override string Name => "S14 Life injury"; protected override void Challenge(ScenarioBuilder b, int c) { Eat(b); Drink(b); Injure(b, c); } }
    [Scenario(15)] public sealed class S15LifeCombined : LifeChallenge { public override string Name => "S15 Life combined"; protected override void Challenge(ScenarioBuilder b, int c) { Hunger(b, c); Thirst(b, c); Injure(b, c); Infect(b, c); } }
}
