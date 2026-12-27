import { describe, expect, it } from 'vitest';

import { allowedImages, allowedNamespaces } from './home-where-is.filter';

// the image 0 runs in the namespaces 0 and 1, the image 1 in 1, the image 2 in 2
const RELATION = [[0, 1], [1], [2]].map((x) => new Set(x));

describe('the filter of a "where is" detail', () => {
  const namespaces = (image: number | null, first: number[] | null = null) => [
    ...allowedNamespaces(3, RELATION, image, first && new Set(first)),
  ];
  const images = (namespace: number | null, first: number[] | null = null) => [
    ...allowedImages(3, RELATION, namespace, first && new Set(first)),
  ];

  it('allows everything without a selection', () => {
    expect([namespaces(null), images(null)]).toEqual([
      [0, 1, 2],
      [0, 1, 2],
    ]);
  });

  it('allows the namespaces of the image, and the images of the namespace', () => {
    expect([namespaces(0), namespaces(1), namespaces(2)]).toEqual([[0, 1], [1], [2]]);
    expect([images(0), images(1), images(2)]).toEqual([[0], [0, 1], [2]]);
  });

  it('allows the images of the first selection, and the namespaces of any of them', () => {
    expect(images(null, [1, 2])).toEqual([1, 2]);
    expect(namespaces(null, [1, 2])).toEqual([1, 2]);
    expect([images(null, []), namespaces(null, [])]).toEqual([[], []]);
  });

  it('allows only what goes with both selections', () => {
    expect(images(1, [1, 2])).toEqual([1]);
    expect(namespaces(0, [1])).toEqual([1]);
    expect([images(0, [2]), namespaces(2, [0])]).toEqual([[], []]);
  });

  it('allows nothing for an image without its namespaces, or without a detail', () => {
    expect([...allowedNamespaces(3, RELATION, 9, null)]).toEqual([]);
    expect([...allowedNamespaces(0, [], null, null), ...allowedImages(0, [], null, null)]).toEqual([]);
    expect([...allowedImages(4, RELATION, 1, null)]).toEqual([0, 1]);
  });
});
