import {
  CdkFixedSizeVirtualScroll,
  CdkVirtualForOf,
  CdkVirtualScrollViewport,
} from '@angular/cdk/scrolling';
import { DatePipe } from '@angular/common';
import { Component, effect, inject, input, untracked, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NonNullableFormBuilder, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import type { StatementEntry } from '../../core/api/statement.models';
import { BrlPipe } from '../../shared/pipes/brl.pipe';
import { type StatementFilters, StatementStore } from './data/statement.store';

/** Altura fixa de cada linha (px). O scroll virtual precisa dela para saber quais itens estão visíveis. */
export const ROW_HEIGHT = 72;

/** Quantas linhas antes do fim começa a buscar a próxima página (para o usuário não ver o "carregando"). */
const PREFETCH_ROWS = 10;

/**
 * Extrato com scroll virtual: mesmo com milhares de lançamentos, só as ~15 linhas visíveis (mais uma
 * margem) existem no DOM. As outras são recicladas conforme o scroll. Sem isso, cada página de 50
 * aumentaria o DOM e o scroll ficaria pesado no celular.
 */
@Component({
  selector: 'app-statement-page',
  imports: [
    RouterLink,
    ReactiveFormsModule,
    DatePipe,
    BrlPipe,
    CdkVirtualScrollViewport,
    CdkFixedSizeVirtualScroll,
    CdkVirtualForOf,
  ],
  providers: [StatementStore],
  templateUrl: './statement.page.html',
  styleUrl: './statement.page.scss',
})
export default class StatementPage {
  protected readonly store = inject(StatementStore);
  protected readonly rowHeight = ROW_HEIGHT;

  /** :id da rota (withComponentInputBinding). */
  readonly id = input.required<string>();

  protected readonly filters = inject(NonNullableFormBuilder).group({
    period: this.store.filters().period,
    direction: this.store.filters().direction,
  });

  private readonly viewport = viewChild(CdkVirtualScrollViewport);

  constructor() {
    effect(() => {
      const id = this.id();
      untracked(() => this.store.load(id));
    });

    this.filters.valueChanges
      .pipe(takeUntilDestroyed())
      .subscribe(() => this.store.setFilters(this.filters.getRawValue() as StatementFilters));
  }

  /** Chamado a cada mudança do primeiro item visível: perto do fim, pede a próxima página. */
  protected onScroll(): void {
    const viewport = this.viewport();
    if (!viewport || !this.store.hasMore()) return;
    const { end } = viewport.getRenderedRange();
    if (end >= this.store.items().length - PREFETCH_ROWS) this.store.loadMore();
  }

  protected readonly trackById = (_: number, entry: StatementEntry): string => entry.id;
}
