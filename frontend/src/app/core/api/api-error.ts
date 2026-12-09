import { HttpErrorResponse } from '@angular/common/http';

/** Corpo de erro do backend: ProblemDetails (RFC 9457) com as extensões code, traceId e errors. */
export interface ProblemDetails {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
  code?: string;
  traceId?: string;
  errors?: Record<string, string[]>;
}

/**
 * Erro de API já normalizado. Os componentes nunca lidam com HttpErrorResponse:
 * recebem sempre um ApiError, com mensagem pronta para exibir e o `code` estável para decidir o que fazer.
 */
export class ApiError extends Error {
  constructor(
    readonly status: number,
    message: string,
    readonly code?: string,
    readonly fieldErrors: Record<string, string[]> = {},
    readonly traceId?: string,
  ) {
    super(message);
    this.name = 'ApiError';
  }

  /** 0 = sem resposta (rede, CORS, API fora do ar). */
  get isNetworkError(): boolean {
    return this.status === 0;
  }

  get isServerError(): boolean {
    return this.status >= 500;
  }

  static from(response: HttpErrorResponse): ApiError {
    if (response.status === 0) {
      return new ApiError(0, 'Não foi possível conectar ao servidor. Verifique sua conexão.');
    }

    const problem = isProblemDetails(response.error) ? response.error : {};
    const message =
      problem.detail ??
      firstFieldError(problem.errors) ??
      problem.title ??
      defaultMessage(response.status);

    return new ApiError(
      response.status,
      message,
      problem.code,
      problem.errors ?? {},
      problem.traceId,
    );
  }
}

function isProblemDetails(body: unknown): body is ProblemDetails {
  return typeof body === 'object' && body !== null && ('title' in body || 'status' in body);
}

function firstFieldError(errors?: Record<string, string[]>): string | undefined {
  return errors ? Object.values(errors).flat()[0] : undefined;
}

function defaultMessage(status: number): string {
  if (status === 404) return 'Recurso não encontrado.';
  if (status >= 500) return 'Erro inesperado no servidor. Tente novamente em instantes.';
  return 'Não foi possível concluir a operação.';
}
