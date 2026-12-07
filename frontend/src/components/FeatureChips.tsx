import { featureGroups } from '../features';
import type { CarFeature } from '../types';

/** The car's features as icon chips, grouped (Comfort, Tech, Safety, Practical). Empty groups are left out. */
export function FeatureChips({ features }: { features: CarFeature[] }) {
  const has = new Set(features);
  const groups = featureGroups
    .map((g) => ({ ...g, features: g.features.filter((f) => has.has(f.key)) }))
    .filter((g) => g.features.length > 0);
  if (groups.length === 0) return null;

  return (
    <div className="feature-groups">
      {groups.map((g) => (
        <section key={g.name} className="feature-group" aria-labelledby={`features-${g.name}`}>
          <h3 id={`features-${g.name}`}>{g.name}</h3>
          <ul className="feature-chips">
            {g.features.map(({ key, label, icon: Icon }) => (
              <li key={key}><Icon className="ico" aria-hidden="true" />{label}</li>
            ))}
          </ul>
        </section>
      ))}
    </div>
  );
}
