import { inject, Injectable } from '@angular/core';
import { PersistenceService } from '@core/persistence/persistence.service';
import { StringUtils } from '@shared/utils/string.utils';

@Injectable({
  providedIn: 'root',
})
export class AccessTrackingService {
  // how many visits are kept: the last ones, one per UTC day (not a number of calendar days)
  private readonly maxDays = 20;
  private readonly persistence = inject(PersistenceService);

  trackAccess(componentBaseKey: string): AccessDay[] {
    const key = StringUtils.toCamelCase(`${componentBaseKey}.access days`);

    const raw = this.persistence.getString(key);
    const stored = raw === null ? null : PersistenceService.parseObject<AccessDay[]>(raw);
    let days: AccessDay[] = Array.isArray(stored) ? stored : [];
    if (raw !== null && stored === null) {
      this.persistence.remove(key); // unreadable value
    }

    const now = new Date();
    const todayUtc = now.toISOString().substring(0, 10);
    const nowUtc = now.toISOString();

    days = days.filter((d) => d.day !== todayUtc);

    days.unshift({
      day: todayUtc,
      utc: nowUtc,
    });

    days = days.slice(0, this.maxDays);

    this.persistence.setObject(key, days);

    return days;
  }
}

export interface AccessDay {
  day: string;
  utc: string;
}
