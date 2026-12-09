import { DOCUMENT } from '@angular/common';
import { Injectable, effect, inject, signal } from '@angular/core';

export type Theme = 'light' | 'dark';

const STORAGE_KEY = 'novabank.theme';

/**
 * Tema claro/escuro. Sem escolha salva, o CSS segue o sistema operacional (prefers-color-scheme).
 * Ao escolher, gravamos data-theme no <html>, e os tokens em styles/themes trocam as cores.
 */
@Injectable({ providedIn: 'root' })
export class ThemeService {
  private readonly document = inject(DOCUMENT);
  private readonly root = this.document.documentElement;

  readonly theme = signal<Theme>(this.initialTheme());

  constructor() {
    // effect: roda agora e toda vez que o signal mudar
    effect(() => {
      const theme = this.theme();
      this.root.dataset['theme'] = theme;
      localStorage.setItem(STORAGE_KEY, theme);
    });
  }

  toggle(): void {
    this.theme.update((theme) => (theme === 'dark' ? 'light' : 'dark'));
  }

  private initialTheme(): Theme {
    const saved = localStorage.getItem(STORAGE_KEY);
    if (saved === 'light' || saved === 'dark') return saved;
    const prefersDark = this.document.defaultView?.matchMedia?.(
      '(prefers-color-scheme: dark)',
    ).matches;
    return prefersDark ? 'dark' : 'light';
  }
}
