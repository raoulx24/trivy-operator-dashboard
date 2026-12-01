import { inject, Injectable } from '@angular/core';
import { PersistenceService } from '@core/persistence/persistence.service';

@Injectable({
  providedIn: 'root',
})
export class AccessTrackingService {
  private readonly maxDays = 10;
  private readonly persistence = inject(PersistenceService);

  trackAccess(componentBaseKey: string): AccessDay[] {
    const key = PersistenceService.toCamelCase(`${componentBaseKey}.access days`);

    const stored = this.persistence.getObject<AccessDay[]>(key);
    let days: AccessDay[] = Array.isArray(stored) ? stored : [];
    if (stored === null && this.persistence.getString(key) !== null) {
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
