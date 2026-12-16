import { ChangeDetectionStrategy, Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { MAT_DIALOG_DATA, MatDialogModule } from '@angular/material/dialog';
import { MatButtonModule } from '@angular/material/button';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { Subject, firstValueFrom, takeUntil } from 'rxjs';
import { FormatBytesPipe } from '../../../../shared/pipes/format-bytes.pipe';

interface MemoryMeasurement { key: string; keyBase64: string; type: string; ttlSeconds: number | null; memoryBytes: number | null; }
interface MemoryPage { keys: MemoryMeasurement[]; nextCursor: string | null; missingCount: number; }
interface AnalyzerData { connectionId: string; pattern: string; database: number; }

@Component({
  selector: 'app-memory-analyzer',
  standalone: true,
  imports: [MatDialogModule, MatButtonModule, MatProgressBarModule, FormatBytesPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './memory-analyzer.component.html'
})
export class MemoryAnalyzerComponent implements OnInit {
  readonly data: AnalyzerData = inject(MAT_DIALOG_DATA);
  private readonly http = inject(HttpClient);
  private readonly destroyRef = inject(DestroyRef);
  private readonly stopRequests = new Subject<void>();
  private readonly limit = 1000;
  private readonly pageLimit = 100;
  readonly running = signal(true);
  readonly items = signal<MemoryMeasurement[]>([]);
  readonly pages = signal(0);
  readonly missing = signal(0);
  readonly status = signal('Scanning…');
  readonly unavailable = computed(() => this.items().filter(item => item.memoryBytes === null).length + this.missing());
  readonly biggest = computed(() => [...this.items()].sort((a, b) => (b.memoryBytes ?? -1) - (a.memoryBytes ?? -1)).slice(0, 100));
  readonly namespaces = computed(() => {
    const groups = new Map<string, { name: string; count: number; bytes: number; unavailable: number }>();
    for (const item of this.items()) {
      const separator = item.key.indexOf(':');
      const name = separator < 0 ? '(no namespace)' : item.key.slice(0, separator) || '(empty namespace)';
      const group = groups.get(name) ?? { name, count: 0, bytes: 0, unavailable: 0 };
      group.count++;
      if (item.memoryBytes === null) group.unavailable++;
      else group.bytes += item.memoryBytes;
      groups.set(name, group);
    }
    return [...groups.values()].sort((a, b) => b.bytes - a.bytes);
  });

  constructor() { this.destroyRef.onDestroy(() => { this.stopRequests.next(); this.stopRequests.complete(); }); }
  ngOnInit(): void { void this.scan(); }
  stop(): void { this.stopRequests.next(); this.running.set(false); this.status.set('Stopped: this report is incomplete.'); }

  exportReport(): void {
    const report = {
      pattern: this.data.pattern, database: this.data.database, status: this.status(), pagesScanned: this.pages(),
      missingKeys: this.missing(), unavailableMeasurements: this.unavailable(),
      note: 'SCAN is not a point-in-time snapshot; MEMORY USAGE can use sampling. KeyBase64 preserves binary names.',
      namespaces: this.namespaces(), keys: this.items()
    };
    const url = URL.createObjectURL(new Blob([JSON.stringify(report, null, 2)], { type: 'application/json' }));
    const link = document.createElement('a');
    link.href = url;
    link.download = `redis-memory-report-${Date.now()}.json`;
    link.click();
    URL.revokeObjectURL(url);
  }

  private async scan(): Promise<void> {
    const unique = new Map<string, MemoryMeasurement>();
    let cursor: string | null = null;
    try {
      do {
        let params = new HttpParams().set('pattern', this.data.pattern).set('database', this.data.database).set('count', 100);
        if (cursor) params = params.set('cursor', cursor);
        const page = await firstValueFrom(this.http.get<MemoryPage>(
          `/api/v1/connections/${this.data.connectionId}/memory-analysis`, { params }
        ).pipe(takeUntil(this.stopRequests)), { defaultValue: null });
        if (!page || !this.running()) return;
        this.pages.update(value => value + 1);
        this.missing.update(value => value + page.missingCount);
        for (const item of page.keys) {
          if (!unique.has(item.keyBase64) && unique.size < this.limit) unique.set(item.keyBase64, item);
        }
        this.items.set([...unique.values()]);
        cursor = page.nextCursor;
        if (unique.size >= this.limit || this.pages() >= this.pageLimit) {
          this.status.set('Sample limit reached: this report may be incomplete.');
          return;
        }
      } while (cursor);
      this.status.set('Scan completed. Results reflect a changing keyspace and may be sampled by Redis.');
    } catch (error: unknown) {
      const problem = error as { error?: { detail?: string }; message?: string };
      this.status.set(`Scan stopped: ${problem.error?.detail || problem.message || 'memory analysis failed'}. This report is incomplete.`);
    } finally {
      this.running.set(false);
    }
  }
}
