using IC2.Host.Observation;

namespace IC2.Experiments;

/// <summary>Classical Faithful removes the entire defeated army. Losses include this risk.</summary>
public readonly record struct FocusForecast(double Win, double OwnRetained, double EnemyRetained)
{
    public double DestructionRisk => 1 - Win;

    public double ExpectedStrength(double startingStrength) => startingStrength * OwnRetained;

    /// <summary>Scale the defender's headcount while keeping the observed mix and quality.
    /// The first relative feature is log headcount, so the odds scale by a power.</summary>
    public double DefenceAfterWin(FocusForecast firstFight)
    {
        if (firstFight.Win <= 0) return 0;
        var fraction = Math.Clamp(firstFight.OwnRetained / firstFight.Win, 0, 1);
        var adjusted = Win * Math.Pow(fraction, Victory[2]);
        return adjusted == 0 ? 0 : adjusted / (adjusted + DestructionRisk);
    }

    public bool CanAttack(bool urgent, bool precious)
    {
        if (urgent) return Win >= 0.53 && OwnRetained >= 0.14;
        return precious ? Win >= 0.82 && OwnRetained >= 0.40 : Win >= 0.68 && OwnRetained >= 0.27;
    }

    // Logistic win and conditional survivor fits from tools/Experiments/strategy/model.py.
    // The feature order is shared with the training script. Only the opponent gets +3.
    private static readonly double[] Victory = [-1.67688, 0.17536, 5.66246, 0.33213, 2.64569, 3.38966, 0.30465, 7.77889, 2.02787, 4.91987, 8.3858, 1.1112, 1.04166, 0.95238, 0.52969, 0.88156];
    private static readonly double[] Own = [-0.52908, 0.073, 1.78022, 0.36245, 0.88635, 1.07912, 0.25429, 2.22335, -0.04534, 1.58561, 2.38317, 0.15631, -0.3298, 0.60217, 0.14046, 0.24284];
    private static readonly double[] Enemy = [1.1568, -0.03313, -1.50097, -0.16609, -0.77305, -1.39816, -0.04455, -1.05367, -0.27612, -1.00326, -1.6232, -1.03653, -1.06184, -0.29039, -0.45853, -0.6197];

    public static FocusForecast Estimate(ForceView own, ForceView enemy, bool attack)
    {
        var a = Profile(own, 0);
        var b = Profile(enemy, 3);
        if (a.Length == 0) return new(0, 0, 1);
        if (b.Length == 0) return new(1, 1, 0);

        double Predict(double[] weights)
        {
            var z = weights[0] + (attack ? weights[1] : 0);
            for (var i = 0; i < a.Length; i++)
                z += weights[i + 2] * (a[i] - b[i]);
            for (var i = 4; i < a.Length; i++)
                z += weights[i + 7] * a[i];
            return 1 / (1 + Math.Exp(-z));
        }

        var p = Predict(Victory);
        return new(p, p * Predict(Own), (1 - p) * Predict(Enemy));
    }

    private static double[] Profile(ForceView army, int bonus)
    {
        double men = 0, quality = 0, morale = 0, largest = 0;
        double heavy = 0, bows = 0, lightHorse = 0, heavyHorse = 0;
        foreach (var unit in army.Units)
        {
            men += unit.Troops;
            quality += unit.Troops * unit.Quality;
            // Midpoint of the tactical quality draw, with the copy-in bounds.
            morale += unit.Troops * Math.Clamp((army.Morale ?? 70) + bonus + 2 * unit.Quality, 60, 90);
            largest = Math.Max(largest, unit.Troops);
            switch (unit.UnitTypeId)
            {
                case "heavy_infantry": heavy += unit.Troops; break;
                case "archers": bows += unit.Troops; break;
                case "light_cavalry": lightHorse += unit.Troops; break;
                case "heavy_cavalry": heavyHorse += unit.Troops; break;
            }
        }
        return men == 0 ? [] : [Math.Log(men), Math.Log(army.Units.Count), quality / (5 * men),
            morale / (70 * men), largest / men, heavy / men, bows / men, lightHorse / men, heavyHorse / men];
    }
}
