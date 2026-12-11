import data from './data/places.json';
import type { HandoverType } from './types';

/** A place customers can pick in the booking form. The same file is read by the API (Services/PlaceCatalog.cs). */
export interface Place {
  /** Stable key saved on bookings, e.g. "nueva-ecija/san-jose-city". Never rename one that is in use. */
  id: string;
  name: string;
  kind: 'province' | 'city' | 'municipality';
  province: string;
  region: string;
  islandGroup: 'Luzon' | 'Visayas' | 'Mindanao';
  /** Approximate one-way road km from San Jose City. Missing = can't be reached by car (island provinces). */
  km?: number;
  /** Steep mountain roads: the distance fee is 20% more. */
  mountain?: boolean;
}

/** All places, already in dropdown order: San Jose City (launch area) first, then A-Z. */
export const places = data.places as Place[];

/** "Meet the owner" happens only in this city (San Jose City, the launch area), at one of these spots or another typed place. */
export const meetingCityId: string = data.meetingCityId;
export const meetingPoints: string[] = data.meetingPoints;

const byId = new Map(places.map((p) => [p.id, p]));
export const findPlace = (id: string | null | undefined): Place | undefined => (id ? byId.get(id) : undefined);

/** The grey line under a name: "Nueva Ecija, Central Luzon", or just the region for a province. */
export const placeContext = (p: Place) => (p.kind === 'province' ? p.region : `${p.province}, ${p.region}`);

/** "150 km · Mountain roads" for the destination list; empty for San Jose City itself. */
export const placeDistance = (p: Place) =>
  p.km ? `${p.km.toLocaleString('en-PH')} km${p.mountain ? ' · Mountain roads' : ''}` : '';

/** How a chosen place reads in sentences: "San Jose City, Nueva Ecija", or "Cebu" for a province. */
export const placeLabel = (p: Place) => (p.kind === 'province' ? p.name : `${p.name}, ${p.province}`);

/**
 * The pick-up text shown in the Review step. The server builds the saved text the same way
 * (BookingsController.Create), so Review, Payment and My trips read alike.
 */
export function describePickup(handover: HandoverType, placeId: string | null, detail: string): string {
  if (handover === 'Airport') return detail;
  const place = findPlace(placeId);
  const where = place ? placeLabel(place) : '';
  return [detail.trim(), where].filter(Boolean).join(', ');
}

/**
 * Lowercase and without accents, so "munoz" finds "Muñoz" and "NUEVA" finds "Nueva Ecija".
 * NFD splits "ñ" into "n" + a combining mark, which the regex then removes.
 */
export const fold = (s: string) => s.normalize('NFD').replace(/[̀-ͯ]/g, '').toLowerCase().trim();

const searchText = new Map(places.map((p) => [p.id, fold(`${p.name} ${p.province} ${p.region}`)]));

/**
 * Trips may only go to places on mainland Luzon that a car can reach by road (the server checks this too, in
 * BookingService.Create). Other places stay in the file so older bookings still show their names.
 */
export const destinationPlaces = places.filter((p) => p.islandGroup === 'Luzon' && p.km !== undefined);

/** Destinations whose name, province or region contains every typed word (in any order). Empty query = all. */
export function searchPlaces(query: string): Place[] {
  const words = fold(query).split(/\s+/).filter(Boolean);
  if (words.length === 0) return destinationPlaces;
  return destinationPlaces.filter((p) => {
    const text = searchText.get(p.id)!;
    return words.every((w) => text.includes(w));
  });
}
