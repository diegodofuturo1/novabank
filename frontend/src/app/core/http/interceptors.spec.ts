import {
  HttpClient,
  HttpErrorResponse,
  provideHttpClient,
  withInterceptors,
} from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { FakeOidc, provideFakeOidc } from '../../testing/fake-oidc';
import { ApiError } from '../api/api-error';
import { NotificationService } from '../notifications/notification.service';
import { CORRELATION_ID_HEADER, correlationIdInterceptor } from './correlation-id.interceptor';
import { errorInterceptor } from './error.interceptor';
import { LoadingService, loadingInterceptor } from './loading';

const API = '/api/v1/accounts';
const KEYCLOAK_TOKEN = 'http://localhost:8080/realms/novabank/protocol/openid-connect/token';

describe('interceptors HTTP', () => {
  let http: HttpClient;
  let backend: HttpTestingController;
  let notifications: NotificationService;
  let oidc: FakeOidc;

  beforeEach(() => {
    oidc = new FakeOidc();
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideFakeOidc(oidc),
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

  const fail = async (url: string, status: number, body: object | null = null) => {
    const result = firstValueFrom(http.get(url));
    backend.expectOne(url).flush(body, { status, statusText: 'Erro' });
    return result.catch((e: unknown) => e);
  };

  it('adiciona o X-Correlation-Id nas chamadas da API', () => {
    http.get(API).subscribe();
    const request = backend.expectOne(API);
    expect(request.request.headers.get(CORRELATION_ID_HEADER)).toMatch(/^[0-9a-f-]{36}$/);
    request.flush([]);
  });

  it('NÃO adiciona o header em outros domínios (evita preflight de CORS no Keycloak)', () => {
    http.post(KEYCLOAK_TOKEN, 'grant_type=refresh_token').subscribe();
    const request = backend.expectOne(KEYCLOAK_TOKEN);
    expect(request.request.headers.has(CORRELATION_ID_HEADER)).toBe(false);
    request.flush({});
  });

  it('liga e desliga o loading', () => {
    const loading = TestBed.inject(LoadingService);
    http.get(API).subscribe();
    expect(loading.isLoading()).toBe(true);

    backend.expectOne(API).flush({});
    expect(loading.isLoading()).toBe(false);
  });

  it('converte ProblemDetails 422 em ApiError sem notificar (a tela trata)', async () => {
    const error = await fail(`${API}/1/withdrawals`, 422, {
      status: 422,
      title: 'Regra de negócio violada',
      detail: 'Saldo insuficiente.',
      code: 'account.insufficient_funds',
    });

    expect(error).toBeInstanceOf(ApiError);
    expect(error).toMatchObject({
      status: 422,
      code: 'account.insufficient_funds',
      message: 'Saldo insuficiente.',
    });
    expect(notifications.notifications()).toHaveLength(0);
  });

  it('usa o primeiro erro de campo quando não há detail (400 de validação)', async () => {
    const error = (await fail(API, 400, {
      status: 400,
      title: 'One or more validation errors occurred.',
      errors: { holderName: ['Nome obrigatório.'] },
    })) as ApiError;

    expect(error.message).toBe('Nome obrigatório.');
    expect(error.fieldErrors).toEqual({ holderName: ['Nome obrigatório.'] });
  });

  it('403 fica com a tela (sem notificação global)', async () => {
    const error = (await fail(API, 403, {
      status: 403,
      title: 'Acesso negado',
      code: 'access.not_owner',
    })) as ApiError;

    expect(error.code).toBe('access.not_owner');
    expect(notifications.notifications()).toHaveLength(0);
  });

  it('401 encerra a sessão local e volta ao login guardando a página', async () => {
    oidc.signIn();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);

    await fail(API, 401);

    expect(oidc.logoffLocal).toHaveBeenCalled();
    expect(notifications.notifications()[0].message).toContain('sessão expirou');
    expect(navigate).toHaveBeenCalledWith(['/login'], { queryParams: { returnUrl: '/' } });
  });

  it('429 (rate limit do gateway) avisa para aguardar', async () => {
    await fail(API, 429);

    expect(notifications.notifications()[0].message).toContain('Aguarde');
  });

  it('erro 500 vira notificação global', async () => {
    await fail(API, 500);

    expect(notifications.notifications()[0]).toMatchObject({ kind: 'error' });
  });

  it('falha de rede (status 0) vira notificação global', async () => {
    const result = firstValueFrom(http.get(API));
    backend.expectOne(API).error(new ProgressEvent('error'));

    const error = (await result.catch((e: unknown) => e)) as ApiError;
    expect(error.isNetworkError).toBe(true);
    expect(notifications.notifications()[0].message).toContain('conectar');
  });

  it('erro de outro domínio (Keycloak) passa intacto: quem trata é a biblioteca OIDC', async () => {
    const error = await fail(KEYCLOAK_TOKEN, 400, { error: 'invalid_grant' });

    expect(error).toBeInstanceOf(HttpErrorResponse);
    expect(oidc.logoffLocal).not.toHaveBeenCalled();
    expect(notifications.notifications()).toHaveLength(0);
  });
});
