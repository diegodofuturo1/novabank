import {
  Component,
  ElementRef,
  afterRenderEffect,
  computed,
  effect,
  inject,
  input,
  untracked,
  viewChild,
} from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { AuthStore } from '../../core/auth/auth.store';
import { MoneyInputDirective } from '../../shared/forms/money-input.directive';
import { BrlPipe } from '../../shared/pipes/brl.pipe';
import { FieldError } from '../../shared/ui/field-error';
import { formatBrl } from '../../shared/utils/money';
import { AppValidators } from '../../shared/validators/validators';
import { AccountsStore } from '../accounts/data/accounts.store';
import { TransferWizardStore, WIZARD_STEPS } from './data/transfer-wizard.store';

/**
 * Assistente de transferência em 4 passos: destinatário → valor → confirmação → resultado.
 * Cada passo é um formulário pequeno (menos erro, melhor no celular); o estado entre os passos fica no
 * TransferWizardStore. O resultado chega em tempo real (SignalR), com polling de reserva.
 */
@Component({
  selector: 'app-transfer-page',
  imports: [ReactiveFormsModule, RouterLink, MoneyInputDirective, FieldError, BrlPipe],
  providers: [TransferWizardStore],
  templateUrl: './transfer.page.html',
  styleUrl: './transfer.page.scss',
})
export default class TransferPage {
  protected readonly wizard = inject(TransferWizardStore);
  protected readonly accounts = inject(AccountsStore);
  private readonly auth = inject(AuthStore);
  private readonly fb = inject(NonNullableFormBuilder);

  /** ?de=<id da conta>: vindo da tela da conta, ela já aparece escolhida como origem. */
  readonly de = input<string>();

  protected readonly steps = WIZARD_STEPS;
  protected readonly sourceAccounts = computed(() =>
    this.accounts.entities().filter((account) => account.status === 'Active'),
  );

  protected readonly recipientForm = this.fb.group({
    branch: ['0001', [Validators.required, Validators.pattern(/^\d{4}$/)]],
    number: ['', [Validators.required, Validators.pattern(/^\d{8}-?\d$/)]],
  });

  protected readonly amountForm = this.fb.group({
    sourceId: ['', Validators.required],
    amount: [null as number | null, [Validators.required, AppValidators.money({ max: 1_000_000 })]],
  });

  private readonly stepHeading = viewChild<ElementRef<HTMLElement>>('stepHeading');

  constructor() {
    // Acesso direto pela URL: garante as contas do usuário no store
    this.accounts.loadByCpf(computed(() => this.auth.session()?.cpf ?? ''));

    // Pré-seleciona a origem (a do ?de= ou a primeira) assim que as contas chegarem
    effect(() => {
      const options = this.sourceAccounts();
      const preferred = this.de();
      untracked(() => {
        const control = this.amountForm.controls.sourceId;
        if (control.value || options.length === 0) return;
        control.setValue(options.find((a) => a.id === preferred)?.id ?? options[0].id);
      });
    });

    // Acessibilidade: a cada passo, o foco vai para o título dele (o leitor de tela anuncia onde está)
    let firstRender = true;
    afterRenderEffect(() => {
      this.wizard.step();
      const heading = this.stepHeading();
      if (firstRender) {
        firstRender = false;
        return;
      }
      heading?.nativeElement.focus();
    });
  }

  protected async findRecipient(): Promise<void> {
    if (this.recipientForm.invalid) {
      this.recipientForm.markAllAsTouched();
      return;
    }
    const { branch, number } = this.recipientForm.getRawValue();
    await this.wizard.findRecipient(branch, number);
  }

  protected chooseAmount(): void {
    const { amount: amountControl } = this.amountForm.controls;
    if (this.amountForm.invalid) {
      this.amountForm.markAllAsTouched();
      return;
    }
    const { sourceId, amount } = this.amountForm.getRawValue();
    if (amount === null) return;

    // O backend é quem garante o saldo (a saga recusa). Aqui é só para avisar antes, sem ida e volta.
    const balance = this.accounts.entityMap()[sourceId]?.balance ?? 0;
    if (amount > balance) {
      amountControl.setErrors({
        balance: `Saldo insuficiente. Disponível: ${formatBrl(balance)}.`,
      });
      amountControl.markAsTouched();
      return;
    }
    this.wizard.chooseAmount(sourceId, amount);
  }

  protected restart(): void {
    this.wizard.restart();
    this.recipientForm.reset();
    this.amountForm.controls.amount.reset(null);
  }
}
