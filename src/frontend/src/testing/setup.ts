// runs before the spec files (angular.json, test target): what the app uses of the browser and jsdom does not have.
// The stubs do nothing; a spec that needs an answer from them (e.g. a matching media query) replaces them with vi.stubGlobal

const matchMediaStub = (query: string): MediaQueryList => ({
  matches: false,
  media: query,
  onchange: null,
  addEventListener: () => undefined,
  removeEventListener: () => undefined,
  addListener: () => undefined,
  removeListener: () => undefined,
  dispatchEvent: () => false,
});

class ResizeObserverStub implements ResizeObserver {
  readonly observe = () => undefined;
  readonly unobserve = () => undefined;
  readonly disconnect = () => undefined;
}

globalThis.matchMedia ??= matchMediaStub;
globalThis.ResizeObserver ??= ResizeObserverStub;
