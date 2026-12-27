import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { InMemoryPersistenceService } from '../../../testing/in-memory-persistence.service';
import { LocalStoragePersistenceService } from './local-storage-persistence.service';
import { PersistenceService } from './persistence.service';

describe('PersistenceService', () => {
  let service: PersistenceService;

  beforeEach(() => {
    service = new InMemoryPersistenceService();
  });

  it('returns null for what was never saved', () => {
    expect(service.getString('x')).toBeNull();
    expect(service.getBoolean('x')).toBeNull();
    expect(service.getNumber('x')).toBeNull();
    expect(service.getObject('x')).toBeNull();
  });

  it('reads back what it saved', () => {
    service.setString('string', '');
    service.setBoolean('boolean', false);
    service.setNumber('number', 0);
    service.setObject('object', { a: [1, 2] });

    expect(service.getString('string')).toBe('');
    expect(service.getBoolean('boolean')).toBe(false);
    expect(service.getNumber('number')).toBe(0);
    expect(service.getObject('object')).toEqual({ a: [1, 2] });
  });

  // the data saved by the earlier versions must stay readable
  it('keeps the formats of the saved values', () => {
    service.setBoolean('boolean', true);
    service.setNumber('number', 1.5);
    service.setObject('object', { a: 1 });

    expect(service.getString('boolean')).toBe('true');
    expect(service.getString('number')).toBe('1.5');
    expect(service.getString('object')).toBe('{"a":1}');
  });

  it('forgets a removed value', () => {
    service.setString('x', 'y');
    service.remove('x');

    expect(service.getString('x')).toBeNull();
  });

  it.each([
    ['true', true],
    [' YES ', true],
    ['1', true],
    ['False', false],
    ['no', false],
    ['0', false],
    ['maybe', null],
    ['', null],
  ])('reads "%s" as the boolean %s', (saved, expected) => {
    service.setString('x', saved);

    expect(service.getBoolean('x')).toBe(expected);
  });

  it.each([
    ['42', 42],
    ['-1.5', -1.5],
    ['abc', null],
  ])('reads "%s" as the number %s', (saved, expected) => {
    service.setString('x', saved);

    expect(service.getNumber('x')).toBe(expected);
  });

  it.each(['{broken', 'null', '42', '"text"', ''])('does not take "%s" for an object', (saved) => {
    service.setString('x', saved);

    expect(service.getObject('x')).toBeNull();
  });
});

describe('LocalStoragePersistenceService', () => {
  const service = new LocalStoragePersistenceService();

  beforeEach(() => localStorage.clear());
  afterEach(() => {
    vi.restoreAllMocks();
    localStorage.clear();
  });

  it('saves in the local storage of the browser', () => {
    service.setString('x', 'y');
    expect(localStorage.getItem('x')).toBe('y');

    service.remove('x');
    expect(localStorage.getItem('x')).toBeNull();
  });

  it('lists only the keys with the prefix', () => {
    ['trivyTable.A', 'trivyTable.B', 'splitter.A', 'my.trivyTable.C'].forEach((key) => localStorage.setItem(key, '1'));

    expect(service.keysWithPrefix('trivyTable.').sort()).toEqual(['trivyTable.A', 'trivyTable.B']);
  });

  // privacy modes, a full storage
  it('never throws when the storage does', () => {
    localStorage.setItem('x', 'y');
    const denied = () => {
      throw new Error('denied');
    };
    const spies = (['getItem', 'setItem', 'removeItem', 'key'] as const).map((method) =>
      vi.spyOn(Storage.prototype, method).mockImplementation(denied),
    );

    expect(service.getString('x')).toBeNull();
    expect(() => service.setString('x', 'z')).not.toThrow();
    expect(() => service.remove('x')).not.toThrow();
    expect(service.keysWithPrefix('x')).toEqual([]);
    spies.forEach((spy) => expect(spy).toHaveBeenCalled());
  });
});
