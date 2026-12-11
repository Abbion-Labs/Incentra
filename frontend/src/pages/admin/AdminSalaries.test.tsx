import { act, render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { IntlProvider } from 'react-intl';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { api } from '../../api/client';
import type { EmployeeSalary, PagedResult } from '../../api/types';
import { ToastProvider } from '../../components/common/Toast';
import { mockApiGetDeferred } from '../../test/deferredApi';
import { AdminSalaries } from './AdminSalaries';

function salary(
  employeeId: number,
  employeeFullName: string,
  amount: number,
): EmployeeSalary {
  return {
    id: employeeId * 1000000 + amount,
    version: 3,
    employeeId,
    employeeFullName,
    organizationUnitName: 'Prodaja',
    salary: amount,
    currency: 'RSD',
    effectiveFrom: '2026-01-01',
    effectiveTo: null,
    isCurrent: true,
    updatedAt: '2026-01-01T00:00:00Z',
  };
}

const rows = [salary(1, 'Ana Anić', 60000), salary(2, 'Bora Borić', 32592.5)];
const list: PagedResult<EmployeeSalary> = {
  items: rows,
  page: 1,
  pageSize: 30,
  totalCount: rows.length,
  totalPages: 1,
};

const anaHistoryPath = '/api/employee-salaries/1/history';
const boraHistoryPath = '/api/employee-salaries/2/history';

function rowOf(name: string) {
  return within(screen.getByText(name).closest('tr')!);
}

async function openAnaThenBoraHistory() {
  const pending = mockApiGetDeferred({
    '/api/employee-salaries?page=1&pageSize=30': list,
  });
  render(
    <IntlProvider locale="sr" messages={{}} onError={() => undefined}>
      <ToastProvider>
        <AdminSalaries />
      </ToastProvider>
    </IntlProvider>,
  );

  const user = userEvent.setup();
  await screen.findByText('Ana Anić');
  await user.click(
    rowOf('Ana Anić').getByRole('button', { name: 'admin.salaries.history' }),
  );
  await user.click(
    rowOf('Bora Borić').getByRole('button', { name: 'admin.salaries.history' }),
  );
  expect(pending.has(anaHistoryPath)).toBe(true);
  expect(pending.has(boraHistoryPath)).toBe(true);
  return pending;
}

describe('AdminSalaries history', () => {
  afterEach(() => {
    vi.restoreAllMocks();
  });

  it("does not show the previous employee's history when its response arrives last", async () => {
    const pending = await openAnaThenBoraHistory();

    await act(async () => {
      pending.get(boraHistoryPath)!.resolve([salary(2, 'Bora Borić', 222)]);
    });
    expect(screen.getByText('222')).toBeTruthy();

    await act(async () => {
      pending.get(anaHistoryPath)!.resolve([salary(1, 'Ana Anić', 111)]);
    });
    expect(screen.getByText('222')).toBeTruthy();
    expect(screen.queryByText('111')).toBeNull();
  });

  it('keeps the open history when a stale request fails', async () => {
    const pending = await openAnaThenBoraHistory();

    await act(async () => {
      pending.get(anaHistoryPath)!.reject(new Error('stale failure'));
    });
    expect(screen.queryByText('stale failure')).toBeNull();
    expect(
      rowOf('Bora Borić').getByRole('button', {
        name: 'admin.salaries.hideHistory',
      }),
    ).toBeTruthy();
    expect(screen.getByText('admin.salaries.loadingHistory')).toBeTruthy();

    await act(async () => {
      pending.get(boraHistoryPath)!.resolve([salary(2, 'Bora Borić', 222)]);
    });
    expect(screen.getByText('222')).toBeTruthy();
  });
});

describe('AdminSalaries salary', () => {
  afterEach(() => {
    vi.restoreAllMocks();
  });

  function renderList(immediate: Record<string, unknown> = {}) {
    mockApiGetDeferred({
      '/api/employee-salaries?page=1&pageSize=30': list,
      ...immediate,
    });
    const put = vi.spyOn(api, 'put').mockResolvedValue(rows[0] as never);
    render(
      <IntlProvider locale="sr" messages={{}} onError={() => undefined}>
        <ToastProvider>
          <AdminSalaries />
        </ToastProvider>
      </IntlProvider>,
    );
    return put;
  }

  it('shows the salary as one amount, with its decimals when it has them', async () => {
    renderList();

    await screen.findByText('Ana Anić');
    expect(
      screen.getAllByRole('columnheader').map((header) => header.textContent),
    ).toEqual([
      'admin.employees',
      'evaluation.orgUnitShort',
      'common.salary (RSD)',
      'evaluation.period',
      '',
    ]);
    expect(rowOf('Ana Anić').getByText('60.000')).toBeTruthy();
    expect(rowOf('Bora Borić').getByText('32.592,50')).toBeTruthy();
  });

  it('sends the edited salary with the version it was opened with', async () => {
    const put = renderList();
    const user = userEvent.setup();

    await screen.findByText('Bora Borić');
    await user.click(
      rowOf('Bora Borić').getByRole('button', {
        name: 'admin.salaries.newEntry',
      }),
    );
    const input = screen.getByTitle<HTMLInputElement>('common.salary');
    expect(input.value).toBe('32592.5');
    await user.clear(input);
    await user.type(input, '75000.5');
    await user.click(
      rowOf('Bora Borić').getByRole('button', { name: 'buttons.save' }),
    );

    expect(put).toHaveBeenCalledWith('/api/employee-salaries/2', {
      salary: 75000.5,
      effectiveFrom: new Date().toISOString().slice(0, 10),
      currency: 'RSD',
      version: 3,
    });
  });

  it('adds the first salary of an employee as one amount', async () => {
    const put = renderList({
      '/api/employee-salaries/employees-without-salary?page=1&pageSize=100': {
        items: [
          { employeeId: 7, fullName: 'Vera Verić', organizationUnitName: 'IT' },
        ],
        page: 1,
        pageSize: 100,
        totalCount: 1,
        totalPages: 1,
      },
    });
    const user = userEvent.setup();

    await screen.findByText('Ana Anić');
    await user.click(
      screen.getByRole('button', { name: 'admin.salaries.addSalary' }),
    );
    await user.selectOptions(
      await screen.findByLabelText('admin.employees'),
      '7',
    );
    await user.type(screen.getByLabelText('common.salary (RSD)'), '120000');
    await user.click(screen.getByRole('button', { name: 'buttons.save' }));

    expect(put).toHaveBeenCalledWith(
      '/api/employee-salaries/7',
      expect.objectContaining({ salary: 120000, version: null }),
    );
  });
});
