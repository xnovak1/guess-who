import { ScheduleStatus } from '../data/admin.models';

export const STATUS_LABELS: Readonly<Record<ScheduleStatus, string>> = {
  Today: 'Today',
  Planned: 'Planned',
  Played: 'Played',
  NotAssigned: 'Not assigned',
};

/** Reads a yes / no / any select: `'true'`, `'false'` or `''`. */
export function parseFlag(value: string): boolean | null {
  return value === '' ? null : value === 'true';
}
