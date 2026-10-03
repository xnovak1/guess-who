import { NgTemplateOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, contentChild, input } from '@angular/core';
import { PAGE_SIZES, PagedListView } from '../../data/paged-list.store';
import { TableCell } from './table-cell';

export interface TableColumn {
  readonly key: string;
  readonly label: string;
  /** Sort key sent to the server; columns without one cannot be sorted. */
  readonly sortKey?: string;
  /** Numbers read best right-aligned. */
  readonly align?: 'start' | 'end';
}

/**
 * Table over a server-side paged list: sortable headers, a pager with page sizes and the loading, empty
 * and error states. Cells come from a projected `<ng-template appTableCell>`; filters live outside.
 */
@Component({
  selector: 'app-data-table',
  imports: [NgTemplateOutlet],
  templateUrl: './data-table.html',
  styleUrl: './data-table.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DataTable {
  readonly list = input.required<PagedListView>();
  readonly columns = input.required<readonly TableColumn[]>();
  /** Accessible name of the table. */
  readonly caption = input.required<string>();
  readonly emptyText = input('Nothing matches these filters.');
  /** Rows to emphasize, e.g. today. */
  readonly highlight = input<(row: never) => boolean>(() => false);

  protected readonly cell = contentChild.required(TableCell);
  protected readonly pageSizes = PAGE_SIZES;

  protected readonly range = computed(() => {
    const list = this.list();
    const count = list.items().length;
    if (count === 0) {
      return null;
    }
    const start = (list.page() - 1) * list.pageSize() + 1;
    return { start, end: start + count - 1 };
  });

  protected isSorted(column: TableColumn): boolean {
    return !!column.sortKey && this.list().sort() === column.sortKey;
  }

  protected ariaSort(column: TableColumn): string | null {
    if (!column.sortKey) {
      return null;
    }
    if (!this.isSorted(column)) {
      return 'none';
    }
    return this.list().desc() ? 'descending' : 'ascending';
  }

  protected isHighlighted(row: unknown): boolean {
    return (this.highlight() as (row: unknown) => boolean)(row);
  }

  protected onPageSize(event: Event): void {
    this.list().setPageSize(Number((event.target as HTMLSelectElement).value));
  }
}
