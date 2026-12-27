import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Title } from '@angular/platform-browser';
import { provideRouter, Router } from '@angular/router';
import { beforeEach, describe, expect, it } from 'vitest';

import { CurrentPageService } from './current-page.service';

@Component({ template: '' })
class PageComponent {}

describe('CurrentPageService', () => {
  let service: CurrentPageService;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          { path: '', pathMatch: 'full', component: PageComponent, data: { title: 'Home' } },
          { path: 'images', component: PageComponent, data: { title: 'Image updates' } },
          { path: 'secrets/:id', component: PageComponent, data: { title: 'Exposed Secret Reports' } },
          {
            path: 'sbom',
            data: { title: 'SBOM', titleLines: ['Software', 'Bill of Materials'] },
            children: [{ path: 'detailed', component: PageComponent }],
          },
        ]),
      ],
    });
    service = TestBed.inject(CurrentPageService);
  });

  const goTo = async (url: string) => {
    await TestBed.inject(Router).navigateByUrl(url);
    TestBed.tick();
  };
  const tabTitle = () => TestBed.inject(Title).getTitle();

  it('has no page before the first navigation ends', () => {
    TestBed.tick();

    expect(service.page()).toEqual({ route: null, title: '', titleLines: [''] });
    expect(tabTitle()).toBe('Trivy Operator Dashboard');
  });

  it('gives the path of the route, without its values', async () => {
    await goTo('/secrets/12?tab=1');

    expect(service.route()).toBe('secrets/:id');
    expect(service.title()).toBe('Exposed Secret Reports');
    expect(service.titleLines()).toEqual(['Exposed Secret', 'Reports']);
    expect(tabTitle()).toBe('Exposed Secret Reps - Trivy Operator Dashboard');
  });

  it('keeps a title of one word in one line', async () => {
    await goTo('/');

    expect(service.page()).toEqual({ route: '', title: 'Home', titleLines: ['Home'] });
  });

  it('puts the second of two words in its own line', async () => {
    await goTo('/images');

    expect(service.titleLines()).toEqual(['Image', 'updates']);
  });

  it('takes the title of the closest route that has one, with its lines', async () => {
    await goTo('/sbom/detailed');

    expect(service.page()).toEqual({
      route: 'detailed',
      title: 'SBOM',
      titleLines: ['Software', 'Bill of Materials'],
    });
  });
});
