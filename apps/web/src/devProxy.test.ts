import { expect, test } from 'vitest';
import { devApiTarget } from './devProxy';

test('defaults the development proxy to the local host port', () => {
  expect(devApiTarget(undefined)).toBe('http://127.0.0.1:5180');
});

test('accepts only a loopback HTTP origin for the development proxy', () => {
  expect(devApiTarget('http://127.0.0.1:5199')).toBe('http://127.0.0.1:5199');
  expect(() => devApiTarget('http://example.test:5180')).toThrow(/loopback/i);
  expect(() => devApiTarget('https://127.0.0.1:5180')).toThrow(/loopback/i);
  expect(() => devApiTarget('http://user:secret@127.0.0.1:5180')).toThrow(/loopback/i);
});
