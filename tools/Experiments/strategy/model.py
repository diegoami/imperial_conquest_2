"""Fit human Focus v2 or v3 field forecasts. Requires NumPy and SciPy."""
import argparse
import json
from math import log
from pathlib import Path

import numpy as np
from scipy.optimize import minimize
from scipy.special import expit


def profile(army, bonus):
    units = army['units']
    men = sum(u['troops'] for u in units)
    shares = [sum(u['troops'] for u in units if u['unitTypeId'] == t) / men
              for t in ('heavy_infantry', 'archers', 'light_cavalry', 'heavy_cavalry')]
    quality = sum(u['troops'] * u['quality'] for u in units) / men
    morale = sum(u['troops'] * min(90, max(60, army['morale'] + bonus + 2 * u['quality']))
                 for u in units) / men
    return [log(men), log(len(units)), quality / 5, morale / 70,
            max(u['troops'] for u in units) / men, *shares]


def features(row, copied=False):
    own, foe = row['own'], row['enemy']
    a, b = profile(own, 0), profile(foe, 0 if copied else 3)
    return [1, int(row['attack']), *(i-j for i, j in zip(a, b)), *a[4:]]


def targets(row):
    def left(side, lost):
        return 1 - row[lost] / sum(u['troops'] for u in row[side]['units'])
    return [row['won'], left('own', 'lost'), left('enemy', 'enemyLost')]


def fit(rows):
    x = np.array([features(r) for r in rows])
    y = np.array([targets(r) for r in rows])
    # Condition survival on winning. A Faithful defeat destroys the entire army.
    for i, mask in enumerate([np.ones(len(rows), dtype=bool), y[:, 0] == 1, y[:, 0] == 0]):
        data, target = x[mask], y[mask, i]
        def objective(b):
            z = data @ b
            penalty = b.copy()
            penalty[:2] = 0
            return ((np.logaddexp(0, z) - target * z).sum() + penalty @ penalty / 2,
                    data.T @ (expit(z) - target) + penalty)
        result = minimize(objective, np.zeros(x.shape[1]), jac=True)
        if not result.success:
            raise RuntimeError(result.message)
        yield result.x.round(5).tolist()


def predict(model, rows, copied=False):
    x = np.array([features(r, copied) for r in rows])
    p, us, them = expit(x @ np.array(model).T).T
    return np.column_stack([p, p * us, (1-p) * them])


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('development', type=Path)
    parser.add_argument('--general', choices=['focus-v2', 'focus-v3'], default='focus-v2')
    args = parser.parse_args()
    seed = 5912001 if args.general == 'focus-v3' else 5712001
    rows = list(map(json.loads, args.development.read_text().splitlines()))
    if len(rows) != 6000 or {(r['seed'], r['attack']) for r in rows} != {
            (seed * 10000 + i, attack) for i in range(3000) for attack in (True, False)}:
        raise ValueError('Expected development battles only')
    for coefficients in fit(rows):
        print(coefficients)
