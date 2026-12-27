// how the namespaces and the images of a "where is" detail filter each other: what can still be selected in one list, by the
// selection of the others (null: none). All are indexes in the lists of the detail.
// namespacesOfImage: per image, the namespaces it runs in; firstImages: the images of the selection of the first kind (see
// HomeWhereIsBase.selectedFirst)

export function allowedNamespaces(
  namespaceCount: number,
  namespacesOfImage: ReadonlySet<number>[],
  selectedImage: number | null,
  firstImages: ReadonlySet<number> | null,
): Set<number> {
  const allowed = new Set<number>();

  for (let n = 0; n < namespaceCount; n++) {
    const inFirst = firstImages === null || [...firstImages].some((i) => namespacesOfImage[i]?.has(n));
    if (inFirst && (selectedImage === null || namespacesOfImage[selectedImage]?.has(n))) {
      allowed.add(n);
    }
  }
  return allowed;
}

export function allowedImages(
  imageCount: number,
  namespacesOfImage: ReadonlySet<number>[],
  selectedNamespace: number | null,
  firstImages: ReadonlySet<number> | null,
): Set<number> {
  const allowed = new Set<number>();

  for (let i = 0; i < imageCount; i++) {
    if (
      (firstImages === null || firstImages.has(i)) &&
      (selectedNamespace === null || namespacesOfImage[i]?.has(selectedNamespace))
    ) {
      allowed.add(i);
    }
  }
  return allowed;
}
