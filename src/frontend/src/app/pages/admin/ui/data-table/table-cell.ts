import { Directive, TemplateRef, inject, input } from '@angular/core';

export interface TableCellContext<T> {
  readonly $implicit: T;
  /** Key of the column being rendered. */
  readonly key: string;
}

/**
 * Marks the template that renders the cells of a data table. Binding the table's rows types the
 * template's `let-row` variable: `<ng-template [appTableCell]="list.items()" let-row let-key="key">`.
 */
@Directive({ selector: 'ng-template[appTableCell]' })
export class TableCell<T> {
  readonly appTableCell = input.required<readonly T[]>();
  readonly template = inject<TemplateRef<TableCellContext<T>>>(TemplateRef);

  static ngTemplateContextGuard<T>(_dir: TableCell<T>, ctx: unknown): ctx is TableCellContext<T> {
    return true;
  }
}
