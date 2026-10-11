import type { OrderGroupBy, OrderQuery, OrderView } from './workClient';

export function readOrdersQuery(params: URLSearchParams): OrderQuery {
  const pageValue = Number(params.get('page'));
  const groupBy: OrderGroupBy = params.get('groupBy') === 'status' ? 'status' : 'deadline';
  return {
    search: params.get('search') ?? '',
    inProgress: params.get('inProgress') !== 'false',
    assignedToMe: params.get('assignedToMe') === 'true',
    page: Number.isInteger(pageValue) && pageValue > 0 ? pageValue : 1,
    pageSize: params.get('pageSize') === '100' ? 100 : 50,
    groupBy,
  };
}

export function readOrdersView(params: URLSearchParams): OrderView {
  return params.get('view') === 'list' ? 'list' : 'gallery';
}

export function writeOrdersQuery(query: OrderQuery, view: OrderView): URLSearchParams {
  const params = new URLSearchParams();
  if (query.search.trim().length > 0) {
    params.set('search', query.search);
  }
  if (!query.inProgress) {
    params.set('inProgress', 'false');
  }
  if (query.assignedToMe) {
    params.set('assignedToMe', 'true');
  }
  if (query.page > 1) {
    params.set('page', String(query.page));
  }
  if (query.pageSize !== 50) {
    params.set('pageSize', String(query.pageSize));
  }
  if (query.inProgress && query.groupBy !== 'deadline') {
    params.set('groupBy', query.groupBy);
  }
  if (view === 'list') {
    params.set('view', 'list');
  }
  return params;
}
