export type Visit = {
  stop: string; startUtc: string; endUtc: string; travelMinutes: number; waitMinutes: number;
};
export type ManualPreview = {
  source: 'manual';
  plan: { visits: Visit[]; travelMinutes: number; waitMinutes: number } | null;
};

export const stopKeys = (count: number) => [...'ABCDEF'].slice(0, count);

export function routeRequest(keys: string[], fields: FormData) {
  function minutes(key: string) {
    const value = fields.get(key);
    return typeof value === 'string' && value.trim() ? Number(value) : null;
  }
  return {
    day: fields.get('day'),
    stops: keys.map(stop => ({
      stop, earliestStart: fields.get(stop + 'start'), latestEnd: fields.get(stop + 'end'),
      serviceMinutes: minutes(stop + 'duration')
    })),
    legs: keys.flatMap(from => keys.filter(to => from !== to).map(to => {
      const pair = from + to;
      return fields.has(pair + 'closed') ? { from, to, unreachable: true } : { from, to, minutes: minutes(pair) };
    }))
  };
}
