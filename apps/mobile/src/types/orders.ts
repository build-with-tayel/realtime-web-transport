export const orderStatuses = [
  'Placed',
  'Preparing',
  'OnTheWay',
  'Delivered',
] as const;

export type OrderStatus = (typeof orderStatuses)[number];

export type Order = {
  id: string;
  status: OrderStatus;
  updatedAt: string;
  version: number;
};

export function isOrder(value: unknown): value is Order {
  if (!value || typeof value !== 'object') return false;
  const order = value as Partial<Order>;
  return typeof order.id === 'string' &&
    typeof order.status === 'string' && orderStatuses.includes(order.status) &&
    typeof order.version === 'number' && Number.isSafeInteger(order.version) && order.version >= 0 &&
    typeof order.updatedAt === 'string';
}

