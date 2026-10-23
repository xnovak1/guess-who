import { formatAmount, newIdempotencyKey } from './billing.models';

const UUID_V4 = /^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/;

describe('billing models', () => {
  it('formats whole euros without cents, and cents when there are some', () => {
    expect(formatAmount(300)).toBe('€3');
    expect(formatAmount(250)).toBe('€2.50');
    expect(formatAmount(10000, 'eur')).toBe('€100');
  });

  it('makes a new random UUID for every attempt', () => {
    const first = newIdempotencyKey();
    const second = newIdempotencyKey();

    expect(first).toMatch(UUID_V4);
    expect(second).not.toBe(first);
  });

  it('builds a UUID without crypto.randomUUID (plain-HTTP pages)', () => {
    const randomUUID = crypto.randomUUID;
    Object.defineProperty(crypto, 'randomUUID', { value: undefined, configurable: true });
    try {
      expect(newIdempotencyKey()).toMatch(UUID_V4);
    } finally {
      Object.defineProperty(crypto, 'randomUUID', { value: randomUUID, configurable: true });
    }
  });
});
