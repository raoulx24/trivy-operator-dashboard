import { describe, expect, it } from 'vitest';

import { PurlPartsPipe } from './purl-parts.pipe';

describe('PurlPartsPipe', () => {
  const pipe = new PurlPartsPipe();

  it.each([
    ['pkg:npm/lodash@4.17.21', { type: 'npm', name: 'lodash', version: '4.17.21' }],
    // the namespace is a part of the name
    [
      'pkg:npm/%40angular/core@22.3.0',
      { type: 'npm', name: '@angular/core', version: '22.3.0', namespace: '@angular' },
    ],
    ['pkg:npm/@angular/core@1.0', { type: 'npm', name: '@angular/core', version: '1.0', namespace: '@angular' }],
    ['pkg:npm/@angular/core', { type: 'npm', name: '@angular/core', namespace: '@angular' }],
    [
      'pkg:maven/org.apache.logging.log4j/log4j-core@2.17.1',
      {
        type: 'maven',
        name: 'org.apache.logging.log4j/log4j-core',
        version: '2.17.1',
        namespace: 'org.apache.logging.log4j',
      },
    ],
    [
      'pkg:golang/github.com/foo/bar@v1.2.3#pkg/sub',
      { type: 'golang', name: 'github.com/foo/bar', version: 'v1.2.3', namespace: 'github.com/foo' },
    ],
    // the namespace is the vendor: not a part of the name
    [
      'pkg:deb/ubuntu/libssl3@3.0.13-0ubuntu3?arch=amd64&distro=ubuntu-24.04',
      { type: 'deb', name: 'libssl3', version: '3.0.13-0ubuntu3', namespace: 'ubuntu', distro: 'ubuntu-24.04' },
    ],
    [
      'pkg:apk/alpine/busybox@1.36.1-r5?distro=3.19.1',
      { type: 'apk', name: 'busybox', version: '1.36.1-r5', namespace: 'alpine', distro: '3.19.1' },
    ],
    ['pkg:rpm/redhat/bash@5.1.8', { type: 'rpm', name: 'bash', version: '5.1.8', namespace: 'redhat' }],
  ])('reads %s', (purl, parts) => {
    expect(pipe.transform(purl)).toEqual({ version: undefined, namespace: undefined, distro: undefined, ...parts });
  });

  it('decodes the encoded parts, and leaves the ones it cannot decode', () => {
    expect(pipe.transform('pkg:deb/debian/libstdc%2B%2B6@1%3A12.2')).toMatchObject({
      name: 'libstdc++6',
      version: '1:12.2',
    });
    expect(pipe.transform('pkg:npm/bad%zz@1.0')?.name).toBe('bad%zz');
  });

  it('is lenient with the case, the slashes and the spaces around', () => {
    expect(pipe.transform(' PKG://NPM/Lodash@1.0 ')).toMatchObject({ type: 'npm', name: 'Lodash', version: '1.0' });
  });

  it.each([null, undefined, '', 'lodash@1.0', 'pkg:npm', 'pkg:/', 'pkg:npm/'])('does not read %s', (purl) => {
    expect(pipe.transform(purl)).toBeUndefined();
  });
});
