import { TestBed } from '@angular/core/testing';
import { Subject, of, throwError } from 'rxjs';
import { TransfersApi } from '../../../core/api/transfers-api';
import type { AppNotification } from '../../../core/api/notifications.models';
import type { Transfer } from '../../../core/api/transfers.models';
import { RealtimeService } from '../../../core/realtime/realtime.service';
import { aNotification, aTransfer } from '../../../testing/fixtures';
import { TRACKING_OPTIONS, TrackingTimeoutError, TransferTracker } from './transfer-tracker';

describe('TransferTracker', () => {
  const api = { get: vi.fn() };
  let push: Subject<AppNotification>;
  let tracker: TransferTracker;

  beforeEach(() => {
    vi.useFakeTimers();
    vi.resetAllMocks();
    push = new Subject();
    TestBed.configureTestingModule({
      providers: [
        { provide: TransfersApi, useValue: api },
        { provide: RealtimeService, useValue: { notifications$: push.asObservable() } },
        { provide: TRACKING_OPTIONS, useValue: { pollEveryMs: 5000, giveUpAfterMs: 60000 } },
      ],
    });
    tracker = TestBed.inject(TransferTracker);
  });

  afterEach(() => vi.useRealTimers());

  const results = (id = aTransfer().id) => {
    const out: { value?: Transfer; error?: unknown } = {};
    tracker.track(id).subscribe({
      next: (value) => (out.value = value),
      error: (error: unknown) => (out.error = error),
    });
    return out;
  };

  it('o push do SignalR dispara a consulta na hora (sem esperar o polling)', () => {
    api.get.mockReturnValue(of(aTransfer({ status: 'Completed' })));
    const out = results();

    push.next(aNotification({ transferId: aTransfer().id }));

    expect(api.get).toHaveBeenCalledTimes(1);
    expect(out.value?.status).toBe('Completed');
  });

  it('ignora notificações de outras transferências', () => {
    results();
    push.next(aNotification({ transferId: 'outra' }));
    expect(api.get).not.toHaveBeenCalled();
  });

  it('sem push, o polling encontra o resultado', async () => {
    api.get
      .mockReturnValueOnce(of(aTransfer({ status: 'Requested' })))
      .mockReturnValueOnce(throwError(() => new Error('rede')))
      .mockReturnValueOnce(of(aTransfer({ status: 'Rejected', rejectionReason: 'Limite' })));
    const out = results();

    await vi.advanceTimersByTimeAsync(15000);

    expect(api.get).toHaveBeenCalledTimes(3);
    expect(out.value?.rejectionReason).toBe('Limite');
  });

  it('desiste depois do tempo limite com TrackingTimeoutError', async () => {
    api.get.mockReturnValue(of(aTransfer({ status: 'Requested' })));
    const out = results();

    await vi.advanceTimersByTimeAsync(60000);

    expect(out.error).toBeInstanceOf(TrackingTimeoutError);
  });
});
