using C = Cell.Sim.Rules.CoreRules;
using R = Cell.Sim.Rules.FuelRules;

namespace Cell.Sim.Types
{
    /// <summary>Liver cell (id 15, Liver tissue pool; owner B). Fed (Insulin): takes glucose above normal and stores glycogen.
    /// Below normal glucose: releases glycogen and exports glucose, then makes glucose from amino acids. Burns amino acids
    /// (making urea), fatty acids and glucose. Insulin low: turns fatty acid into the ketone stand-in (lactate) for the brain.</summary>
    [CellType(Budget.TLiverCell)]
    public sealed class LiverCell : ICellType
    {
        public void Define(TypeDef t)
        {
            t.Name = "LiverCell"; t.Roles = Role.None;
            t.Rule(R.LiverBurnGlucoseFed).Rule(R.LiverBurnAmino).Rule(R.LiverBurnFat).Rule(R.LiverBurnGlucose).Rule(R.LiverUseGlycogen).Rule(R.LiverFeedGlucose).Rule(R.LiverBurnGlucoseSmall)
             .Rule(C.MaintainBodyAA).Rule(C.MaintainBodyFA)
             .Rule(R.LiverCoriLowGlu).Rule(R.LiverExportKetone).Rule(R.LiverTakeFattyKeto).Rule(R.LiverTakeFatty).Rule(R.LiverTakeAmino).Rule(R.LiverTakeLactate).Rule(R.LiverCori)
             .Rule(R.LiverExportGlucose)
             .Rule(R.LiverReleaseGlycogenFast).Rule(R.LiverReleaseGlycogen).Rule(R.LiverReleaseGlycogenLow)
             .Rule(R.LiverKetoBig).Rule(R.LiverKeto)                                        // G3: ketone stand-in (Insulin low) whenever the release tiers rest (own tissue glucose at its ceiling).Rule(R.LiverExportGlucoseLow).Rule(R.LiverReleaseGlycogenCounter)
             .Rule(R.LiverCoriFast)                                    // G11
             .Rule(Cell.Sim.Rules.IntegrationRules.LiverCoriFasting)   // I12
             .Rule(R.LiverGluconeo)
             .Rule(R.LiverStoreGlycogen).Rule(R.LiverTakeGlucose)
             .Rule(R.LiverTopUpFat).Rule(R.LiverTopUpGlucose);
            // LC17 (Life world): surplus amino acids are deaminated before more are taken up
            foreach (var r in t.Rules) { if (r.RuleId == R.LiverTakeAmino) t.LifeRule(R.LifeLiverDeaminate); t.LifeRules.Add(r); }
        }
    }
}
