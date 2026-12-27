import { HttpErrorResponse } from '@angular/common/http';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Subject } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { BackendSettingsDto } from '@api/models/backend-settings-dto';
import { OnDemandScanDto } from '@api/models/on-demand-scan-dto';
import { ScanOnDemandService } from '@api/services/scan-on-demand.service';
import { LOG_SINKS } from '@core/logging/log-sink';
import { PersistenceService } from '@core/persistence/persistence.service';
import { MainAppInitService } from '@core/services/main-app-init.service';
import { ScanOnDemandHubService } from '@core/services/scan-on-demand-hub.service';
import { SCAN_ON_DEMAND_WRITE_POLICY, ScanOnDemandWritePolicy } from '@core/services/scan-on-demand-write-policy';
import { ConfirmationService } from '@openng/optimus-ui/api';
import { InMemoryPersistenceService } from '../../../testing/in-memory-persistence.service';
import { RecordingLogSink } from '../../../testing/recording-log-sink';
import { ScanOnDemandComponent } from './scan-on-demand.component';
import { SCAN_POLL_INTERVAL_MS, SUBMIT_FORM_STORAGE_KEY } from './scan-on-demand.constants';

const [VR, SBOM] = ['VulnerabilityReport', 'SbomReport'];
const scan = (id: string, state: string): OnDemandScanDto => ({
  id,
  state,
  image: `nginx:${id}`,
  imageDigest: `sha256:${id}`,
  createdAt: '2026-06-30T10:00:00Z',
  requestedReportTypes: [VR],
  producedReportTypes: [VR],
});

// the class, without its template
describe('ScanOnDemandComponent', () => {
  type Answer = Subject<any>;
  let answers: Record<'list' | 'submit' | 'result' | 'cancel' | 'remove', Answer[]>;
  let sink: RecordingLogSink;
  let persistence: PersistenceService;
  let policy: ScanOnDemandWritePolicy;
  const submitted = vi.fn();
  // says yes to every question
  const confirm = vi.fn((question: { accept?: () => void }) => question.accept?.());
  const settings = signal({} as BackendSettingsDto);
  const isConnected = signal(true);
  const changes = signal(0);

  beforeEach(() => {
    vi.useFakeTimers();
    answers = { list: [], submit: [], result: [], cancel: [], remove: [] };
    const ask = (key: keyof typeof answers) => {
      answers[key].push(new Subject());
      return answers[key].at(-1);
    };
    submitted.mockClear();
    confirm.mockClear();
    settings.set({ isScanOnDemandEnabled: true, scanOnDemandAllowedReportTypes: [VR, SBOM] } as BackendSettingsDto);
    isConnected.set(true);
    policy = { isAllowed: true };
    sink = new RecordingLogSink();
    TestBed.configureTestingModule({
      providers: [
        {
          provide: ScanOnDemandService,
          useValue: {
            getOnDemandScans: () => ask('list'),
            submitOnDemandScan: ({ body }: { body: unknown }) => {
              submitted(body);
              return ask('submit');
            },
            getOnDemandScanResult: () => ask('result'),
            cancelOnDemandScan: () => ask('cancel'),
            deleteOnDemandScan: () => ask('remove'),
          },
        },
        { provide: ScanOnDemandHubService, useValue: { isConnected, changes } },
        { provide: ConfirmationService, useValue: { confirm } },
        { provide: MainAppInitService, useValue: { backendSettingsDto: settings } },
        { provide: PersistenceService, useClass: InMemoryPersistenceService },
        { provide: SCAN_ON_DEMAND_WRITE_POLICY, useFactory: () => policy },
        { provide: LOG_SINKS, useValue: sink, multi: true },
      ],
    });
    TestBed.overrideComponent(ScanOnDemandComponent, { set: { template: '', imports: [], providers: [] } });
    persistence = TestBed.inject(PersistenceService);
  });

  afterEach(() => {
    TestBed.resetTestingModule();
    vi.useRealTimers();
  });

  const open = () => {
    const { componentInstance } = TestBed.createComponent(ScanOnDemandComponent);
    TestBed.tick();
    return componentInstance;
  };
  const answerList = (...scans: OnDemandScanDto[]) => answers.list.at(-1)?.next(scans);
  const problem = (status: number, detail?: string) => new HttpErrorResponse({ status, error: { detail } });

  describe('the list', () => {
    it('is read at start, and on every change the hub tells of', () => {
      const page = open();
      expect([answers.list.length, page.isScansLoading()]).toEqual([1, true]);
      answerList(scan('1', 'Running'));
      expect([page.rows().length, page.isScansLoading()]).toEqual([1, false]);

      changes.update((x) => x + 1);
      TestBed.tick();
      expect([answers.list.length, page.isScansLoading()]).toEqual([2, false]);
    });

    it('is not read while scan on demand is off', () => {
      settings.set({ isScanOnDemandEnabled: false } as BackendSettingsDto);
      open();

      expect(answers.list).toHaveLength(0);
    });

    it('is polled only while the hub is down and a scan is not finished', () => {
      open();
      answerList(scan('1', 'Running'));
      vi.advanceTimersByTime(SCAN_POLL_INTERVAL_MS * 2);
      expect(answers.list).toHaveLength(1);

      isConnected.set(false);
      TestBed.tick();
      answerList(scan('1', 'Running'));
      vi.advanceTimersByTime(SCAN_POLL_INTERVAL_MS);
      expect(answers.list).toHaveLength(3);

      answerList(scan('1', 'Completed'));
      vi.advanceTimersByTime(SCAN_POLL_INTERVAL_MS * 2);
      expect(answers.list).toHaveLength(3);
    });

    it('is not polled any more once the page is left', () => {
      isConnected.set(false);
      open();
      answerList(scan('1', 'Pending'));
      TestBed.resetTestingModule();
      vi.advanceTimersByTime(SCAN_POLL_INTERVAL_MS);

      expect(answers.list).toHaveLength(1);
    });

    it('is searched by image, digest, state and message', () => {
      const page = open();
      answerList(scan('a1', 'Completed'), { ...scan('b2', 'Failed'), failureMessage: 'No such image' });
      const found = (text: string) => {
        page.search.set(text);
        return page.visibleRows().map((x) => x.id);
      };

      expect(['', 'NGINX:A', 'sha256:b', 'fail', 'such'].map(found)).toEqual([
        ['a1', 'b2'],
        ['a1'],
        ['b2'],
        ['b2'],
        ['b2'],
      ]);
    });
  });

  describe('the form', () => {
    it('remembers the image and the types that are still allowed', () => {
      persistence.setObject(SUBMIT_FORM_STORAGE_KEY, { image: 'redis:7', types: [SBOM, 'Old'] });
      const page = open();
      expect([page.image(), page.selectedTypes(), page.changedTypes()]).toEqual(['redis:7', [SBOM], 'SBOM']);

      page.onTypesChange([VR]);
      page.onImageChange('nginx');
      expect(persistence.getObject(SUBMIT_FORM_STORAGE_KEY)).toEqual({ image: 'nginx', types: [VR] });
    });

    it('has all the types when none of the remembered ones is allowed', () => {
      persistence.setObject(SUBMIT_FORM_STORAGE_KEY, { types: ['Old'] });
      const page = open();

      expect([page.image(), page.selectedTypes(), page.changedTypes()]).toEqual(['', [VR, SBOM], null]);
    });

    it('says what is missing, until something is typed', () => {
      const page = open();
      page.onImageChange('  ');
      page.onToolbarAction('scan');
      expect(page.formError()).toContain('Enter an image');
      page.onImageChange('nginx');
      expect(page.formError()).toBeUndefined();

      page.onTypesChange([]);
      page.onToolbarAction('scan');
      expect(page.formError()).toContain('at least one report type');
      expect(submitted).not.toHaveBeenCalled();
    });

    it('submits the scan, then clears the image and reads the list', () => {
      const page = open();
      page.onImageChange(' nginx:1.29 ');
      page.onToolbarAction('scan');
      expect(submitted).toHaveBeenCalledWith({ image: 'nginx:1.29', reportTypes: [VR, SBOM] });
      expect(page.toolbarActions()[0]).toMatchObject({ label: 'Scanning…', disabled: true });

      answers.submit[0].next({ isExisting: false });
      expect([page.image(), page.isSubmitting(), answers.list.length]).toEqual(['', false, 2]);
      expect(sink.entries).toEqual([]);
    });

    it('says that the same scan is already there', () => {
      const page = open();
      page.submit({ image: 'nginx', types: [VR] });
      answers.submit[0].next({ isExisting: true });

      expect(sink.entries).toMatchObject([{ message: 'The same scan is already waiting or running.', toast: true }]);
    });

    it('keeps the image when the server refuses, and shows why', () => {
      const page = open();
      page.onImageChange('evil.io/x');
      page.submitForm();
      answers.submit[0].error(problem(400, 'The registry is not allowed.'));
      expect([page.image(), page.isSubmitting(), page.formError()]).toEqual([
        'evil.io/x',
        false,
        'The registry is not allowed.',
      ]);

      page.submitForm();
      expect(page.formError()).toBeUndefined();
      answers.submit[1].error(new Error('down'));
      expect(page.formError()).toBe('The scan could not be submitted.');
    });

    it('submits nothing in a build that may not scan', () => {
      policy = { isAllowed: false, image: 'demo:1', reason: 'Not in the demo' };
      const page = open();
      page.submitForm();

      expect([page.image(), submitted.mock.calls.length]).toEqual(['demo:1', 0]);
      expect(page.toolbarActions()[0]).toMatchObject({ disabled: true, title: 'Not in the demo' });
    });
  });

  describe('the actions of a row', () => {
    const act = (page: ScanOnDemandComponent, col: string, dto: OnDemandScanDto) => {
      answerList(dto);
      page.onRowAction({ row: page.rows()[0], col });
    };

    it('asks before each, then does it and reads the list', () => {
      const page = open();
      act(page, 'cancel', scan('1', 'Running'));
      answers.cancel[0].next(undefined);
      expect([confirm.mock.calls.length, answers.list.length]).toEqual([1, 2]);

      act(page, 'delete', scan('1', 'Failed'));
      answers.remove[0].next(undefined);
      expect([confirm.mock.calls.length, answers.list.length]).toEqual([2, 3]);

      act(page, 'rescan', scan('1', 'Failed'));
      expect(submitted).toHaveBeenCalledWith({ image: 'nginx:1', reportTypes: [VR] });
    });

    it('does not cancel a finished scan, nor delete or inspect one that is not', () => {
      const page = open();
      act(page, 'cancel', scan('1', 'Completed'));
      act(page, 'delete', scan('1', 'Running'));
      act(page, 'inspect', scan('1', 'Running'));

      expect(confirm).not.toHaveBeenCalled();
      expect(page.isCollapsed()).toBe(false);
      expect(sink.entries.map((x) => [x.level, x.toast])).toEqual(Array(3).fill(['info', true]));
    });

    it('shows why the server refused, and reads the list', () => {
      const page = open();
      act(page, 'cancel', scan('1', 'Running'));
      answers.cancel[0].error(problem(409, 'It has finished meanwhile.'));

      expect(sink.entries).toMatchObject([{ level: 'error', message: 'It has finished meanwhile.' }]);
      expect(answers.list).toHaveLength(2);
    });
  });

  describe('the result', () => {
    const inspect = (page: ScanOnDemandComponent, digest: string) => {
      page.inspect(digest);
      TestBed.tick();
    };
    const escape = () => document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));

    it('is the one of the last scan inspected', () => {
      const page = open();
      inspect(page, 'a');
      inspect(page, 'b');
      answers.result[1].next({ image: 'b' });
      answers.result[0].next({ image: 'a' });

      expect(page.result()?.image).toBe('b');
    });

    it('goes back to the list when it no longer exists', () => {
      const page = open();
      inspect(page, 'a');
      answers.result[0].error(problem(404));

      expect(page.isCollapsed()).toBe(false);
      expect(sink.entries).toMatchObject([{ level: 'info', toast: true }]);
    });

    it('is left with Esc, unless something over it takes it', () => {
      const page = open();
      inspect(page, 'a');
      const dialog = document.body.appendChild(document.createElement('div'));
      dialog.setAttribute('role', 'dialog');
      escape();
      expect(page.isCollapsed()).toBe(true);

      dialog.remove();
      escape();
      expect(page.isCollapsed()).toBe(false);
    });
  });
});
