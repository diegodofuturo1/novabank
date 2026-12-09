import { computed, inject } from '@angular/core';
import { tapResponse } from '@ngrx/operators';
import { patchState, signalStore, withComputed, withMethods, withState } from '@ngrx/signals';
import { rxMethod } from '@ngrx/signals/rxjs-interop';
import { firstValueFrom, pipe, switchMap, tap } from 'rxjs';
import { AccountsApi } from '../../../core/api/accounts-api';
import type { Recipient } from '../../../core/api/accounts.models';
import { ApiError } from '../../../core/api/api-error';
import { TransfersApi } from '../../../core/api/transfers-api';
import type { Transfer } from '../../../core/api/transfers.models';
import { AccountsStore } from '../../accounts/data/accounts.store';
import { TrackingTimeoutError, TransferTracker } from './transfer-tracker';

export type WizardStep = 'recipient' | 'amount' | 'review' | 'result';
export type Tracking = 'idle' | 'waiting' | 'done' | 'timeout';

export const WIZARD_STEPS: readonly { id: WizardStep; label: string }[] = [
  { id: 'recipient', label: 'Destinatário' },
  { id: 'amount', label: 'Valor' },
  { id: 'review', label: 'Confirmação' },
  { id: 'result', label: 'Resultado' },
];

/** Mensagens por `code` do ProblemDetails (a regra é do backend; o texto, da tela). */
const ERROR_MESSAGES: Record<string, string> = {
  'account.recipient_not_found': 'Não encontramos uma conta ativa com essa agência e número.',
  'transfer.same_account': 'Escolha uma conta de destino diferente da conta de origem.',
  'transfer.invalid_amount': 'Valor inválido.',
  'transfer.requester_without_cpf': 'Seu usuário não tem CPF cadastrado para transferir.',
  'idempotency.key_reused': 'Os dados mudaram. Revise e confirme de novo.',
};

interface WizardState {
  step: WizardStep;
  recipient: Recipient | null;
  sourceId: string | null;
  amount: number | null;
  /**
   * Chave de idempotência do pedido. Nasce quando o usuário chega à confirmação e é REUSADA se ele clicar
   * em "Confirmar" de novo depois de uma falha de rede: o servidor reconhece a chave e não transfere duas vezes.
   * Se ele voltar e mudar os dados, nasce outra (mesma chave com outros dados seria recusada).
   */
  idempotencyKey: string | null;
  transfer: Transfer | null;
  tracking: Tracking;
  busy: boolean;
  error: string | null;
}

const initialState: WizardState = {
  step: 'recipient',
  recipient: null,
  sourceId: null,
  amount: null,
  idempotencyKey: null,
  transfer: null,
  tracking: 'idle',
  busy: false,
  error: null,
};

/**
 * Estado do assistente de transferência. Fornecido no componente da página (não é global):
 * cada visita começa do zero e o acompanhamento é cancelado ao sair da tela.
 */
export const TransferWizardStore = signalStore(
  withState<WizardState>(initialState),
  withComputed(({ step, sourceId, transfer }, accounts = inject(AccountsStore)) => ({
    stepIndex: computed(() => WIZARD_STEPS.findIndex((s) => s.id === step())),
    source: computed(() => {
      const id = sourceId();
      return id ? accounts.entityMap()[id] : undefined;
    }),
    status: computed(() => transfer()?.status ?? null),
  })),
  withMethods(
    (
      store,
      accountsApi = inject(AccountsApi),
      transfersApi = inject(TransfersApi),
      tracker = inject(TransferTracker),
      accounts = inject(AccountsStore),
    ) => {
      const messageFor = (error: unknown): string => {
        if (!(error instanceof ApiError)) return 'Algo deu errado. Tente de novo.';
        if (error.isNetworkError || error.isServerError) {
          // O pedido pode ter chegado ao servidor: a mesma chave de idempotência torna seguro tentar de novo
          return 'Não conseguimos confirmar agora. Tente de novo: a transferência não será feita duas vezes.';
        }
        return (error.code && ERROR_MESSAGES[error.code]) || error.message;
      };

      const track = rxMethod<string>(
        pipe(
          tap(() => patchState(store, { tracking: 'waiting' })),
          switchMap((id) =>
            tracker.track(id).pipe(
              tapResponse({
                next: (transfer) => {
                  // Usuário pode ter começado outra transferência: resultado velho não entra no estado novo
                  if (store.transfer()?.id !== transfer.id) return;
                  patchState(store, { transfer, tracking: 'done' });
                  // O saldo mudou: atualiza a conta de origem no store (o dashboard reflete sozinho)
                  if (transfer.status === 'Completed')
                    void accounts.loadOne(transfer.sourceAccountId);
                },
                error: (error) => {
                  if (store.step() !== 'result') return;
                  patchState(store, {
                    tracking: error instanceof TrackingTimeoutError ? 'timeout' : 'done',
                  });
                },
              }),
            ),
          ),
        ),
      );

      return {
        async findRecipient(branch: string, number: string): Promise<void> {
          patchState(store, { busy: true, error: null });
          try {
            const recipient = await firstValueFrom(accountsApi.findRecipient(branch, number));
            patchState(store, { recipient, step: 'amount' });
          } catch (error) {
            patchState(store, { error: messageFor(error) });
          } finally {
            patchState(store, { busy: false });
          }
        },

        chooseAmount(sourceId: string, amount: number): void {
          if (sourceId === store.recipient()?.id) {
            patchState(store, { error: ERROR_MESSAGES['transfer.same_account'] });
            return;
          }
          const changed = sourceId !== store.sourceId() || amount !== store.amount();
          patchState(store, {
            sourceId,
            amount,
            step: 'review',
            error: null,
            idempotencyKey:
              changed || !store.idempotencyKey() ? crypto.randomUUID() : store.idempotencyKey(),
          });
        },

        back(): void {
          const previous: Partial<Record<WizardStep, WizardStep>> = {
            amount: 'recipient',
            review: 'amount',
          };
          const step = previous[store.step()];
          if (step) patchState(store, { step, error: null });
        },

        async confirm(): Promise<void> {
          const { recipient, sourceId, amount, idempotencyKey } = {
            recipient: store.recipient(),
            sourceId: store.sourceId(),
            amount: store.amount(),
            idempotencyKey: store.idempotencyKey(),
          };
          if (!recipient || !sourceId || amount === null || !idempotencyKey || store.busy()) return;

          patchState(store, { busy: true, error: null });
          try {
            const transfer = await firstValueFrom(
              transfersApi.request(
                { sourceAccountId: sourceId, destinationAccountId: recipient.id, amount },
                idempotencyKey,
              ),
            );
            patchState(store, { transfer, step: 'result' });
            if (transfer.status === 'Requested') {
              track(transfer.id);
            } else {
              patchState(store, { tracking: 'done' });
            }
          } catch (error) {
            patchState(store, { error: messageFor(error) });
          } finally {
            patchState(store, { busy: false });
          }
        },

        restart(): void {
          patchState(store, initialState);
        },
      };
    },
  ),
);
