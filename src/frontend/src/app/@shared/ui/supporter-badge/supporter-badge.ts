import { ChangeDetectionStrategy, Component } from '@angular/core';

/** A small accent heart shown next to the name of players who have donated. */
@Component({
  selector: 'app-supporter-badge',
  templateUrl: './supporter-badge.html',
  styleUrl: './supporter-badge.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    role: 'img',
    'aria-label': 'Supporter',
    title: 'Supporter',
  },
})
export class SupporterBadge {}
