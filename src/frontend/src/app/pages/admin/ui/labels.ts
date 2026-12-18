import { ImportJob, ScheduleStatus } from '../data/admin.models';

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

/** Short state of a background import job, as a badge shows it. */
export function importLabel(job: ImportJob): string {
  switch (job.status) {
    case 'Queued':
      return 'Queued';
    case 'Running':
      return job.kind === 'Summarize' ? 'Summarizing…' : 'Importing…';
    case 'Succeeded':
      return job.kind === 'Summarize' ? 'Summarized' : 'Imported';
    case 'Failed':
      return 'Failed';
  }
}

/** Badge class of a background import job: neutral while queued, accent while running. */
export function importBadge(job: ImportJob): string {
  switch (job.status) {
    case 'Queued':
      return 'badge';
    case 'Running':
      return 'badge running';
    case 'Succeeded':
      return 'badge yes';
    case 'Failed':
      return 'badge no';
  }
}
