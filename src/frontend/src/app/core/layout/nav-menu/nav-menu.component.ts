import { NgTemplateOutlet } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  ElementRef,
  HostListener,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';

import { AlertsService } from '../../services/alerts.service';
import { CurrentPageService } from '../../services/current-page.service';
import { CurrentUserStateService } from '../../services/current-user.service';
import { MainAppInitService } from '../../services/main-app-init.service';
import { KubernetesContextStateService } from '../../state/kubernetes-context-state.service';
import { ToolbarFitDirective } from '../toolbar/toolbar-fit.directive';
import { ToolbarService } from '../toolbar/toolbar.service';

import { MenuItem } from '@openng/optimus-ui/api';
import { BadgeModule } from '@openng/optimus-ui/badge';
import { ButtonModule } from '@openng/optimus-ui/button';
import { DrawerModule } from '@openng/optimus-ui/drawer';
import { MenubarModule } from '@openng/optimus-ui/menubar';
import { PanelMenuModule } from '@openng/optimus-ui/panelmenu';
import { Ripple } from '@openng/optimus-ui/ripple';
import { SelectModule } from '@openng/optimus-ui/select';
import { TagModule } from '@openng/optimus-ui/tag';

import { AppLogoComponent } from '@shared/ui/app-logo/app-logo.component';
import { AppWordmarkComponent } from '@shared/ui/app-wordmark/app-wordmark.component';
import { IconComponent } from '@shared/ui/icon/icon.component';
import { PopoverDirective } from '@shared/ui/popover/popover.directive';
import { ThemeSwitcherComponent } from '@shared/ui/theme-switcher/theme-switcher.component';
import { UserSwitcherComponent } from '@shared/ui/user-switcher/user-switcher.component';
import { buildNavMenuItems, createDrawerNavigator, findSectionIdForRoute } from './nav-menu.items';

@Component({
  selector: 'app-nav-menu',
  standalone: true,
  imports: [
    PopoverDirective,
    FormsModule,
    NgTemplateOutlet,
    MenubarModule,
    DrawerModule,
    PanelMenuModule,
    ButtonModule,
    TagModule,
    BadgeModule,
    SelectModule,
    AppLogoComponent,
    AppWordmarkComponent,
    IconComponent,
    ThemeSwitcherComponent,
    ToolbarFitDirective,
    UserSwitcherComponent,
    Ripple,
  ],
  templateUrl: './nav-menu.component.html',
  styleUrls: ['./nav-menu.component.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class NavMenuComponent {
  private router = inject(Router);
  private alertsService = inject(AlertsService);
  private mainAppInitService = inject(MainAppInitService);
  private currentPageService = inject(CurrentPageService);
  // only true when authentication is enabled and somebody is signed in
  isUserSignedIn = inject(CurrentUserStateService).isSignedIn;
  protected k8sContextState = inject(KubernetesContextStateService);

  isDrawerVisible = signal(false);
  private navigateAndClose = createDrawerNavigator(this.router, this.isDrawerVisible);

  // --- Signals from services ---
  alerts = this.alertsService.alerts;
  backendSettings = this.mainAppInitService.backendSettingsDto;
  activePageTitle = this.currentPageService.title;
  // the name of the page in the toolbar zone: two lines (see CurrentPageService.titleLines)
  activePageTitleLines = this.currentPageService.titleLines;
  // the contextual controls of the page on screen (see ToolbarDirective)
  private toolbar = inject(ToolbarService);
  toolbarTemplate = this.toolbar.template;
  // the filters of the toolbar are in a popover (see ToolbarService.collapseLevel): the bar is less tall
  toolbarCompact = this.toolbar.areFiltersCollapsed;
  // the wordmark is the first to give way when the toolbar does not fit
  isWordmarkHidden = this.toolbar.isWordmarkHidden;
  isToolbarFitted = this.toolbar.isFitted;
  // the panel of the page (see ToolbarPanelDirective), opened over the page by the chevron
  toolbarPanelTemplate = this.toolbar.panelTemplate;
  isToolbarPanelOpen = this.toolbar.isPanelOpen;
  private readonly panelHost = viewChild<ElementRef<HTMLElement>>('panelHost');
  private readonly panelToggle = viewChild('panelToggle', { read: ElementRef<HTMLElement> });

  constructor() {
    // the panel opens at the left of the toolbar zone, or centered when the toolbar is collapsed; it never runs past the
    // edges of the screen (it wraps instead). It is placed again whenever its size changes (its content may come after it
    // is opened) and when the window is resized
    effect((onCleanup) => {
      const panel = this.panelHost()?.nativeElement;
      if (!panel) return;
      const collapsed = this.toolbarCompact();
      const place = () => this.placePanel(panel, collapsed);
      place();
      const observer = new ResizeObserver(place);
      observer.observe(panel);
      window.addEventListener('resize', place);
      onCleanup(() => {
        observer.disconnect();
        window.removeEventListener('resize', place);
      });
    });
  }

  private placePanel(panel: HTMLElement, collapsed: boolean) {
    const margin = 16;
    const screen = document.documentElement.clientWidth; // without the scrollbar
    panel.style.left = '0'; // its container is the toolbar zone: at left 0 the panel starts at the zone
    const zoneLeft = panel.getBoundingClientRect().left;
    // never wider than 90vw
    const available = Math.min(0.9 * screen, collapsed ? screen - 2 * margin : screen - zoneLeft - margin);
    panel.style.maxWidth = Math.max(0, available) + 'px';
    panel.style.minWidth = Math.min(512, Math.max(0, available)) + 'px';
    if (collapsed) {
      // the zone is narrow and sits at the left: the panel is centered on the screen instead
      const width = panel.getBoundingClientRect().width;
      const left = Math.min(Math.max((screen - width) / 2, margin), Math.max(margin, screen - width - margin));
      panel.style.left = left - zoneLeft + 'px';
    }
  }

  // matched against MenuItem.id (= NavEntry.route) in the template
  activeRoute = this.currentPageService.route;

  contexts = this.k8sContextState.contexts;
  selectedContext = this.k8sContextState.selectedContext;

  // --- Derived values ---
  alertsCount = computed(() => this.alerts().length);

  // This replaces the old enabledTrivyReports field
  enabledTrivyReports = computed<string[]>(() => {
    const dto = this.backendSettings();
    if (!dto || !dto.trivyReportConfigDtos) {
      // Backend settings not loaded yet: assume all reports are enabled
      return ['vr', 'vrh', 'sr', 'car', 'esr', 'rar', 'iar', 'cvr', 'csr', 'crar', 'ccr', 'ccar', 'ciar', 'sod', 'iu'];
    }

    const enabledIds = dto.trivyReportConfigDtos
      .filter((x) => x.enabled)
      .map((x) => x.id ?? '')
      .filter((id) => !!id);

    // history, scan on demand and image updates are not Trivy reports; the backend reports them as separate flags
    return [
      ...enabledIds,
      ...(dto.isVrHistoryEnabled ? ['vrh'] : []),
      ...(dto.isScanOnDemandEnabled ? ['sod'] : []),
      ...(dto.isImageUpdatesEnabled ? ['iu'] : []),
    ];
  });

  private menuItems = computed<MenuItem[]>(() => {
    if (!this.backendSettings()) return [];

    return buildNavMenuItems(this.enabledTrivyReports(), this.navigateAndClose);
  });

  // p-panelMenu is OnPush and only re-reads `expanded` when its model input changes. Programmatic changes to
  // `expanded` (auto-expand) bump this, which hands the same item objects over in a new array.
  private modelVersion = signal(0);
  items = computed<MenuItem[]>(() => {
    this.modelVersion();
    return [...this.menuItems()];
  });

  // --- UI actions ---
  onAlertsClick() {
    if (this.router.url === '/alerts') {
      this.alertsService.triggerRefresh();
    } else {
      this.navigateAndClose('alerts');
    }
  }

  openDrawer() {
    this.syncSectionExpansion();
    this.isDrawerVisible.set(true);
  }

  toggleSection(section: MenuItem) {
    section.expanded = !section.expanded;
    this.releaseAutoExpanded(section);
  }

  // clicking a section row is handled by p-panelMenu itself; we only note that the user took over
  onMenuItemClick(item: MenuItem) {
    if (item.items) {
      this.releaseAutoExpanded(item);
    }
  }

  // --- Auto-expand of the section holding the active page ---
  // Applied when the drawer opens (not on navigation), so the user never sees it reshuffle while it slides away.
  // A section we expanded is collapsed again once the active page moves elsewhere, unless the user toggled it meanwhile.
  private autoExpandedSectionId: string | null = null;
  private lastSyncedRoute: string | null = null;

  private syncSectionExpansion() {
    const route = this.activeRoute();
    // once per page, so a section the user collapsed stays collapsed until the next navigation
    if (route === this.lastSyncedRoute) return;
    this.lastSyncedRoute = route;

    const sections = this.menuItems();
    const targetId = findSectionIdForRoute(route);
    let changed = false;

    if (this.autoExpandedSectionId && this.autoExpandedSectionId !== targetId) {
      const previous = sections.find((s) => s.id === this.autoExpandedSectionId);
      if (previous?.expanded) {
        previous.expanded = false;
        changed = true;
      }
      this.autoExpandedSectionId = null;
    }

    const target = targetId ? sections.find((s) => s.id === targetId) : undefined;
    if (target && !target.expanded) {
      target.expanded = true;
      this.autoExpandedSectionId = targetId ?? null;
      changed = true;
    }

    if (changed) {
      this.modelVersion.update((v) => v + 1);
    }
  }

  private releaseAutoExpanded(section: MenuItem) {
    if (section.id === this.autoExpandedSectionId) {
      this.autoExpandedSectionId = null;
    }
  }

  toggleToolbarPanel() {
    this.toolbar.togglePanel();
  }

  // the panel closes with Esc and with a click anywhere else (it only holds information, nothing in it opens an overlay)
  // an Esc that closes it is taken: the page below does not react too (see isEscapeTaken); this listener runs first, as
  // the nav bar is made before any page
  @HostListener('document:keydown.escape', ['$event'])
  onEscape(event: Event) {
    if (this.isToolbarPanelOpen()) {
      event.preventDefault();
      this.toolbar.closePanel();
    }
  }

  @HostListener('document:pointerdown', ['$event'])
  onDocumentPointerDown(event: PointerEvent) {
    if (!this.isToolbarPanelOpen()) return;

    const target = event.target as Node | null;
    const inPanel = !!target && !!this.panelHost()?.nativeElement.contains(target);
    const onToggle = !!target && !!this.panelToggle()?.nativeElement.contains(target);
    if (!inPanel && !onToggle) {
      this.toolbar.closePanel();
    }
  }

  onContextChange(context: string) {
    this.k8sContextState.setSelectedContext(context);
    this.isDrawerVisible.set(false);
  }
}
