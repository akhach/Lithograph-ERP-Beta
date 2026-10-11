import { describe, expect, it } from 'vitest';
import { readOrdersQuery, readOrdersView, writeOrdersQuery } from './ordersQuery';

describe('orders address', () => {
  it('round-trips filters and uses the dashboard defaults', () => {
    const query = readOrdersQuery(new URLSearchParams('search=Cover&groupBy=status&page=2&pageSize=100&assignedToMe=true&inProgress=false&view=list'));
    expect(query).toEqual({
      search: 'Cover',
      inProgress: false,
      assignedToMe: true,
      page: 2,
      pageSize: 100,
      groupBy: 'status',
    });
    expect(readOrdersView(new URLSearchParams('view=list'))).toBe('list');
    expect(readOrdersQuery(new URLSearchParams())).toEqual({
      search: '',
      inProgress: true,
      assignedToMe: false,
      page: 1,
      pageSize: 50,
      groupBy: 'deadline',
    });
    expect(writeOrdersQuery(query, 'list').toString()).toBe('search=Cover&inProgress=false&assignedToMe=true&page=2&pageSize=100&view=list');
    expect(writeOrdersQuery({ ...query, inProgress: true }, 'gallery').toString()).toBe('search=Cover&assignedToMe=true&page=2&pageSize=100&groupBy=status');
  });
});
