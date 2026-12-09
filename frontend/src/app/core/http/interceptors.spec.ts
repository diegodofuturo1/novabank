import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { firstValueFrom } from 'rxjs';
import { ApiError } from '../api/api-error';
import { NotificationService } from '../notifications/notification.service';
import { CORRELATION_ID_HEADER, correlationIdInterceptor } from './correlation-id.interceptor';
import { errorInterceptor } from './error.interceptor';
import { LoadingService, loadingInterceptor } from './loading';

describe('interceptors HTTP', () => {
  let http: HttpClient;
  let backend: HttpTestingController;
  let notifications: NotificationService;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(
          withInterceptors([correlationIdInterceptor, loadingInterceptor, errorInterceptor]),
        ),
        provideHttpClientTesting(), // troca o backend real por um controlável
      ],
    });
    http = TestBed.inject(HttpClient);
    backend = TestBed.inject(HttpTestingController);
    notifications = TestBed.inject(NotificationService);
  });

  afterEach(() => backend.verify()); // falha se sobrou requisição sem resposta

  it('adiciona o X-Correlation-Id', () => {
    http.get('/api/v1/accounts').subscribe();
    const request = backend.expectOne('/api/v1/accounts');
    expect(request.request.headers.get(CORRELATION_ID_HEADER)).toMatch(/^[0-9a-f-]{36}$/);
    request.flush([]);
  });

  it('liga e desliga o loading', () => {
    const loading = TestBed.inject(LoadingService);
    http.get('/x').subscribe();
    expect(loading.isLoading()).toBe(true);

    backend.expectOne('/x').flush({});
    expect(loading.isLoading()).toBe(false);
  });

  it('converte ProblemDetails 422 em ApiError sem notificar (a tela trata)', async () => {
    const result = firstValueFrom(http.post('/withdraw', {}));
    backend.expectOne('/withdraw').flush(
      {
        status: 422,
        title: 'Regra de negócio violada',
        detail: 'Saldo insuficiente.',
        code: 'account.insufficient_funds',
      },
      { status: 422, statusText: 'Unprocessable Entity' },
    );

    const error = await result.catch((e: unknown) => e);
    expect(error).toBeInstanceOf(ApiError);
    expect(error).toMatchObject({
      status: 422,
      code: 'account.insufficient_funds',
      message: 'Saldo insuficiente.',
    });
    expect(notifications.notifications()).toHaveLength(0);
  });

  it('usa o primeiro erro de campo quando não há detail (400 de validação)', async () => {
    const result = firstValueFrom(http.post('/open', {}));
    backend.expectOne('/open').flush(
      {
        status: 400,
        title: 'One or more validation errors occurred.',
        errors: { holderName: ['Nome obrigatório.'] },
      },
      { status: 400, statusText: 'Bad Request' },
    );

    const error = (await result.catch((e: unknown) => e)) as ApiError;
    expect(error.message).toBe('Nome obrigatório.');
    expect(error.fieldErrors).toEqual({ holderName: ['Nome obrigatório.'] });
  });

  it('erro 500 vira notificação global', async () => {
    const result = firstValueFrom(http.get('/boom'));
    backend.expectOne('/boom').flush(null, { status: 500, statusText: 'Server Error' });

    await result.catch(() => undefined);
    expect(notifications.notifications()[0]).toMatchObject({ kind: 'error' });
  });

  it('falha de rede (status 0) vira notificação global', async () => {
    const result = firstValueFrom(http.get('/offline'));
    backend.expectOne('/offline').error(new ProgressEvent('error'));

    const error = (await result.catch((e: unknown) => e)) as ApiError;
    expect(error.isNetworkError).toBe(true);
    expect(notifications.notifications()[0].message).toContain('conectar');
  });
});
