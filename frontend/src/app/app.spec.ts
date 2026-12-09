import { provideRouter } from '@angular/router';
import { render, screen } from '@testing-library/angular';
import { App } from './app';
import { NotificationService } from './core/notifications/notification.service';
import { TestBed } from '@angular/core/testing';

describe('App', () => {
  it('renderiza e exibe notificações globais', async () => {
    const { fixture } = await render(App, { providers: [provideRouter([])] });

    TestBed.inject(NotificationService).success('Conta aberta!');
    await fixture.whenStable();

    expect(screen.getByRole('status').textContent).toContain('Conta aberta!');
  });
});
