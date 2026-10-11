const storageKey = 'orders-return';

export const ordersReturnEvent = 'lithograph-orders-return';

export function rememberOrdersReturn(search: string) {
  sessionStorage.setItem(storageKey, search);
  window.dispatchEvent(new Event(ordersReturnEvent));
}

export function ordersReturnPath(): string {
  const search = sessionStorage.getItem(storageKey) ?? '';
  return `/${search}`;
}
