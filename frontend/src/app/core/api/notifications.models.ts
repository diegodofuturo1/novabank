import type { components } from './notifications.schema';

type Schemas = components['schemas'];

export type AppNotification = Schemas['NotificationResponse'];
export type NotificationList = Schemas['NotificationListResponse'];
export type DeadLetterQueue = Schemas['DeadLetterQueueInfo'];
export type ReplayResult = Schemas['ReplayResponse'];

export type AppNotificationKind = 'transfer_completed' | 'transfer_rejected';
