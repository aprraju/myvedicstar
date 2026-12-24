/**
 * The Parashari divisional charts (BPHS), written from the rules and not from the product: D2 Sun and Moon hora, D24
 * from Leo or Cancer, D30 unequal. `reference.spec.ts` checks this copy against every case before it relies on it.
 */
const SIGNS = [
  ...['Aries', 'Taurus', 'Gemini', 'Cancer', 'Leo', 'Virgo'],
  ...['Libra', 'Scorpio', 'Sagittarius', 'Capricorn', 'Aquarius', 'Pisces'],
];
/** End of each part of a sign in D30, and the sign it belongs to. */
const TRIMSAMSA = {
  odd: [
    [5, 0],
    [10, 10],
    [18, 8],
    [25, 2],
    [30, 6],
  ],
  even: [
    [5, 1],
    [12, 5],
    [20, 11],
    [25, 9],
    [30, 7],
  ],
} as const;

export function vargaSign(division: number, longitude: number): string {
  const whole = ((longitude % 360) + 360) % 360;
  const sign = Math.floor(whole / 30);
  const degree = whole - 30 * sign;
  const part = Math.min(Math.floor((degree * division) / 30), division - 1);
  const odd = sign % 2 === 0;
  const start: Readonly<Record<number, () => number>> = {
    2: () => (degree < 15 === odd ? 4 : 3),
    3: () => sign + 4 * part,
    4: () => sign + 3 * part,
    7: () => sign + part + (odd ? 0 : 6),
    9: () => sign * 9 + part,
    10: () => sign + part + (odd ? 0 : 8),
    12: () => sign + part,
    16: () => sign * 16 + part,
    20: () => sign * 20 + part,
    24: () => (odd ? 4 : 3) + part,
    27: () => sign * 27 + part,
    30: () => TRIMSAMSA[odd ? 'odd' : 'even'].find(([end]) => degree < end)![1],
    40: () => (odd ? 0 : 6) + part,
    45: () => [0, 4, 8][sign % 3]! + part,
    60: () => sign + part,
  };
  const rule = start[division];
  if (!rule) throw new Error(`No rule for D${division}.`);
  return SIGNS[rule() % 12]!;
}
