import { destinations, usable, type Journal } from './material';
import { placeName, type StoredArticle } from './warehouses';

function units(value: string) {
  const [whole, fraction = ''] = value.split('.');
  return BigInt(whole + fraction.padEnd(6, '0'));
}

export function prepareRefill({ stock, hazard, refill }: StoredArticle, journal: Journal) {
  const source = refill?.source;
  if (!source || !refill) throw 409;
  const from = journal.destinations.find(site => site.accountId === source.accountId);
  const to = destinations(journal.destinations, hazard).find(site => site.accountId === stock.id);
  if (!from || !to || from.sequence !== source.sequence || to.sequence !== stock.sequence) throw 409;
  const options = from.places.flatMap(place => usable(journal.labels, place.id, null).map(row => ({
    row, name: placeName(place), maximum: units(row.free) < units(source.quantity) ? row.free : source.quantity
  })));
  if (!options.length) throw 409;
  options.sort((a, b) => Number(units(b.maximum) - units(a.maximum)));
  return { stock, source, options, targets: to.places, serial: !!journal.tracking?.serial, missing: refill.missing };
}

export type RefillPlan = ReturnType<typeof prepareRefill>;

export function allowedRefill(quantity: string, maximum: string) {
  if (!/^[0-9]{1,9}([.][0-9]{1,6})?$/.test(quantity)) return false;
  const value = units(quantity);
  return value > 0n && value <= units(maximum);
}
