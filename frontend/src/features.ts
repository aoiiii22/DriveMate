import type { LucideIcon } from 'lucide-react';
import {
  AirVent, Armchair, Baby, Bluetooth, Camera, Cctv, Container, Disc3, Luggage, Navigation, PawPrint,
  Radar, ShieldCheck, Smartphone, Sofa, Sun, Ticket, Usb,
} from 'lucide-react';
import type { CarFeature, VehicleSpecs } from './types';

export interface FeatureInfo {
  key: CarFeature;
  label: string;
  icon: LucideIcon;
}

/** The fixed feature list, grouped as on the car page. Must match the C# enum CarFeature (the server rejects others). */
export const featureGroups: { name: string; features: FeatureInfo[] }[] = [
  {
    name: 'Comfort',
    features: [
      { key: 'AirConditioning', label: 'Air conditioning', icon: AirVent },
      { key: 'LeatherSeats', label: 'Leather seats', icon: Armchair },
      { key: 'Sunroof', label: 'Sunroof', icon: Sun },
      { key: 'ThirdRowSeats', label: 'Third-row seats', icon: Sofa },
    ],
  },
  {
    name: 'Tech',
    features: [
      { key: 'Bluetooth', label: 'Bluetooth', icon: Bluetooth },
      { key: 'CarPlayAndroidAuto', label: 'Apple CarPlay / Android Auto', icon: Smartphone },
      { key: 'UsbCharging', label: 'USB charging', icon: Usb },
      { key: 'Dashcam', label: 'Dashcam', icon: Cctv },
      { key: 'Gps', label: 'GPS', icon: Navigation },
    ],
  },
  {
    name: 'Safety',
    features: [
      { key: 'Airbags', label: 'Airbags', icon: ShieldCheck },
      { key: 'Abs', label: 'ABS brakes', icon: Disc3 },
      { key: 'ReverseCamera', label: 'Reverse camera', icon: Camera },
      { key: 'ParkingSensors', label: 'Parking sensors', icon: Radar },
      { key: 'ChildSeat', label: 'Child seat available', icon: Baby },
    ],
  },
  {
    name: 'Practical',
    features: [
      { key: 'RoofRack', label: 'Roof rack', icon: Container },
      { key: 'LargeTrunk', label: 'Large trunk', icon: Luggage },
      { key: 'PetFriendly', label: 'Pet friendly', icon: PawPrint },
      { key: 'TollTag', label: 'Toll tag (Autosweep / Easytrip RFID)', icon: Ticket },
    ],
  },
];

/**
 * Fills in the photo/feature lists when an older API (from before galleries existed) leaves them out,
 * e.g. while the frontend has been deployed but the server hasn't yet. Without this the car page crashes.
 */
export function withSpecs<T extends VehicleSpecs>(car: T): T {
  const partial = car as Partial<VehicleSpecs>;
  return {
    ...car,
    photos: partial.photos ?? [],
    features: partial.features ?? [],
    year: partial.year ?? null,
    color: partial.color ?? null,
    engineLiters: partial.engineLiters ?? null,
    kmPerLitre: partial.kmPerLitre ?? null,
  };
}

const byKey =new Map(featureGroups.flatMap((g) => g.features).map((f) => [f.key, f]));
export const featureInfo = (key: CarFeature) => byKey.get(key);

/** The few features search can filter on (short labels for the filter chips). */
export const searchFeatures: { key: CarFeature; label: string }[] = [
  { key: 'AirConditioning', label: 'Aircon' },
  { key: 'Bluetooth', label: 'Bluetooth' },
  { key: 'ChildSeat', label: 'Child seat' },
];

/** "2022 · Silver · 1.5 L · 16 km/L": only the details the owner filled in. */
export function specLine(v: Pick<VehicleSpecs, 'year' | 'color' | 'engineLiters' | 'kmPerLitre'>): string[] {
  return [
    v.year != null ? String(v.year) : null,
    v.color,
    v.engineLiters != null ? `${v.engineLiters} L engine` : null,
    v.kmPerLitre != null ? `${v.kmPerLitre} km/L` : null,
  ].filter((s): s is string => Boolean(s));
}
