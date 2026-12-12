import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { IntlProvider } from 'react-intl';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { api } from '../../../api/client';
import type { EvaluationContent, EvaluationHistory } from '../../../api/types';
import { flattenMessages, translationsLocale } from '../../../i18n';
import { stubMatchMedia } from '../../../test/browserStubs';
import { EvaluationHistoryButton } from './EvaluationHistoryButton';

const { auth } = vi.hoisted(() => ({
  auth: { user: { employeeId: 2 as number | null } },
}));
vi.mock('../../../auth/AuthContext', () => ({ useAuth: () => auth }));

const unrated = { value: 0, label: '/' };
const plan: EvaluationContent = {
  conversationAt: null,
  evaluatorComment: null,
  conditionsFulfilled: true,
  conditionsNotMetComment: null,
  goals: [
    { description: 'Prvi cilj', weight: 30, rating: unrated, comment: null },
    { description: 'Drugi cilj', weight: 70, rating: unrated, comment: null },
  ],
  conditions: ['Uslov'],
  criteria: ['Kriterijum'],
  measures: [],
  training: {
    trainingDescription: null,
    knowledgeDescription: null,
    developmentDescription: null,
    evaluatorComment: null,
  },
  goalsAverage: null,
  measuresAverage: null,
  overallAverage: null,
  descriptiveRatingName: null,
};

const three = { value: 3, label: 'Zadovoljava' };
const four = { value: 4, label: 'Ističe se' };
const rated: EvaluationContent = {
  ...plan,
  goals: [
    { ...plan.goals[0], rating: three },
    { ...plan.goals[1], rating: three, comment: 'Kasni' },
  ],
  measures: [
    {
      measureTypeId: 1,
      code: 'INITIATIVE',
      name: 'Inicijativa',
      rating: three,
      comment: null,
    },
  ],
  overallAverage: 3,
};

const corrected: EvaluationContent = {
  ...rated,
  goals: [rated.goals[0], { ...rated.goals[1], rating: four, comment: null }],
  overallAverage: 3.35,
};

const versions: EvaluationHistory['versions'] = [
  {
    id: 30,
    number: 3,
    savedAt: '2026-12-11T12:00:00Z',
    savedByName: 'Jovan Ocenjivač',
    status: 'Returned',
    statusChanges: [],
    content: corrected,
  },
  {
    id: 20,
    number: 2,
    savedAt: '2026-12-10T12:00:00Z',
    savedByName: 'Jovan Ocenjivač',
    status: 'Draft',
    statusChanges: [
      {
        id: 1,
        fromStatus: 'Draft',
        toStatus: 'Submitted',
        changedByUserId: 1,
        changedByRoleCode: 'EVALUATOR',
        comment: null,
        changedAt: '2026-12-10T12:01:00Z',
      },
      {
        id: 2,
        fromStatus: 'Submitted',
        toStatus: 'Returned',
        changedByUserId: 2,
        changedByRoleCode: 'CONTROLLER',
        comment: 'Proveriti drugi cilj',
        changedAt: '2026-12-10T13:00:00Z',
      },
    ],
    content: rated,
  },
  {
    id: 10,
    number: 1,
    savedAt: '2026-12-01T12:00:00Z',
    savedByName: null,
    status: 'Draft',
    statusChanges: [],
    content: plan,
  },
];

const history: EvaluationHistory = {
  createdAt: '2026-11-20T12:00:00Z',
  versions,
};

function renderButton() {
  return render(
    <IntlProvider
      locale="sr-Latn-RS"
      messages={flattenMessages(translationsLocale('sr'))}
    >
      <EvaluationHistoryButton
        evaluation={{
          id: 5,
          employeeId: 7,
          employeeFullName: 'Ana Anić',
          year: 2026,
          quarter: 3,
        }}
      />
    </IntlProvider>,
  );
}

async function openHistory() {
  await userEvent.click(
    screen.getByRole('button', { name: 'Istorija izmena' }),
  );
  return within(screen.getByRole('dialog'));
}

function describedChanges() {
  return within(screen.getByRole('tooltip'))
    .getAllByRole('listitem')
    .map((item) => item.textContent);
}

describe('EvaluationHistoryButton', () => {
  beforeEach(() => {
    stubMatchMedia(true);
    auth.user.employeeId = 2;
  });

  afterEach(() => {
    vi.restoreAllMocks();
    vi.unstubAllGlobals();
  });

  it('lists the versions with what changed in each', async () => {
    const get = vi.spyOn(api, 'get').mockResolvedValue(history);
    renderButton();
    expect(get).not.toHaveBeenCalled();

    const dialog = await openHistory();
    const latest = await dialog.findByRole('button', { name: /Verzija 3/ });
    expect(get).toHaveBeenCalledWith('/api/evaluations/5/snapshots');

    // Izmene nisu u spisku, nego tek kad se mišem pređe preko verzije.
    expect(latest.textContent).not.toContain('Cilj');
    await userEvent.hover(latest);
    expect(describedChanges()).toEqual([
      'Cilj 2Ocena: 3 → 4Komentar: Kasni',
      'ProsekUkupno: 3.00 → 3.35',
    ]);
    // Komentar je obrisan, pa je precrtan.
    expect(screen.getByRole('tooltip').querySelector('del')?.textContent).toBe(
      'Kasni',
    );

    const second = dialog.getByRole('button', { name: /Verzija 2/ });
    expect(second.textContent).toContain('Poslato → Vraćeno');
    await userEvent.hover(second);
    expect(describedChanges()).toEqual([
      'Cilj 1Ocena: / → 3',
      'Cilj 2Ocena: / → 3Komentar: Kasni',
      'PreduzimljivostOcena: / → 3',
      'ProsekUkupno: / → 3.00',
    ]);
    expect(screen.getByRole('tooltip').querySelector('del')).toBeNull();
    expect(second.getAttribute('aria-describedby')).toBe(
      screen.getByRole('tooltip').id,
    );

    // Oblačić ostaje dok je miš na njemu, da bi dug mogao da se skroluje, a
    // klik u njemu ne zatvara istoriju.
    await userEvent.click(screen.getByRole('tooltip'));
    expect(describedChanges()).toHaveLength(4);
    await userEvent.unhover(screen.getByRole('tooltip'));
    expect(screen.queryByRole('tooltip')).toBeNull();
    await userEvent.hover(dialog.getByRole('button', { name: /Verzija 1/ }));
    expect(screen.queryByRole('tooltip')).toBeNull();

    // Prva verzija nosi datum kreiranja ocene, ne datum svog čuvanja.
    expect(
      dialog.getByRole('button', { name: /Verzija 1/ }).textContent,
    ).toMatch(/^Verzija 120\.11\.2026\. \d\d:\d\dOcena kreirana$/);
  });

  it('lists the changes under the chosen version on a touch screen', async () => {
    stubMatchMedia(false);
    vi.spyOn(api, 'get').mockResolvedValue(history);
    renderButton();
    const dialog = await openHistory();
    const latest = await dialog.findByRole('button', { name: /Verzija 3/ });
    const second = dialog.getByRole('button', { name: /Verzija 2/ });
    const under = (version: HTMLElement) =>
      version.closest('li')?.textContent ?? '';
    expect(under(latest)).toContain('Ocena: 3 → 4');
    expect(under(second)).not.toContain('Cilj');

    await userEvent.click(second);

    expect(under(second)).toContain('Ukupno: / → 3.00');
    expect(under(latest)).not.toContain('Cilj');
    expect(screen.queryByRole('tooltip')).toBeNull();
  });

  it('marks what changed, with the earlier value crossed out', async () => {
    vi.spyOn(api, 'get').mockResolvedValue(history);
    renderButton();
    const dialog = await openHistory();
    await dialog.findByRole('button', { name: /Verzija 3/ });
    const marked = () =>
      [...document.querySelectorAll('.evaluation-history__changed')].map(
        (element) => element.textContent,
      );
    const crossedOut = () =>
      [...document.querySelectorAll('.evaluation-history__content del')].map(
        (del) => del.textContent,
      );

    // Cilj 2: ocena 3 → 4, a komentar „Kasni“ je obrisan.
    expect(marked()).toHaveLength(1);
    expect(marked()[0]).toContain('Drugi cilj');
    expect(crossedOut()).toEqual(['Kasni', '3']);

    // Sve je prvi put ocenjeno, pa ranijih vrednosti nema.
    await userEvent.click(dialog.getByRole('button', { name: /Verzija 2/ }));
    expect(marked()).toHaveLength(3);
    expect(crossedOut()).toEqual([]);

    // Prva verzija nema prethodnu.
    await userEvent.click(dialog.getByRole('button', { name: /Verzija 1/ }));
    expect(marked()).toEqual([]);
  });

  it('shows an earlier version for reading only', async () => {
    vi.spyOn(api, 'get').mockResolvedValue(history);
    const write = [
      vi.spyOn(api, 'put'),
      vi.spyOn(api, 'post'),
      vi.spyOn(api, 'delete'),
    ];
    renderButton();
    const dialog = await openHistory();

    await userEvent.click(
      await dialog.findByRole('button', { name: /Verzija 2/ }),
    );

    // Obrisani komentar i razlog vraćanja i dalje se vide.
    expect(dialog.getByText('Kasni')).toBeTruthy();
    expect(dialog.getByText('Proveriti drugi cilj')).toBeTruthy();

    // Sem zatvaranja i izbora verzije nema nijedne radnje ni polja za unos.
    expect(dialog.queryAllByRole('textbox')).toHaveLength(0);
    expect(dialog.queryAllByRole('radio')).toHaveLength(0);
    expect(dialog.getAllByRole('button')).toHaveLength(versions.length + 1);
    write.forEach((call) => expect(call).not.toHaveBeenCalled());
  });

  it('shows only when the evaluation was created while it has no versions', async () => {
    vi.spyOn(api, 'get').mockResolvedValue({ ...history, versions: [] });
    renderButton();

    const dialog = await openHistory();

    expect(
      await dialog.findByText(/^Ocena kreirana: 20\.11\.2026\./),
    ).toBeTruthy();
    expect(dialog.queryByText(/Verzija/)).toBeNull();
  });

  it('shows the error when loading fails', async () => {
    vi.spyOn(api, 'get').mockRejectedValue(new Error('Nema veze'));
    renderButton();

    const dialog = await openHistory();

    expect(await dialog.findByText('Nema veze')).toBeTruthy();
  });

  it('closes with Escape and returns the focus to the button', async () => {
    vi.spyOn(api, 'get').mockResolvedValue(history);
    renderButton();
    await openHistory();

    await userEvent.keyboard('{Escape}');

    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(document.activeElement).toBe(
      screen.getByRole('button', { name: 'Istorija izmena' }),
    );
  });

  it('is not offered to the person the evaluation is about', () => {
    auth.user.employeeId = 7;
    renderButton();

    expect(screen.queryByRole('button')).toBeNull();
  });
});
