import { Alert, Badge, Button, Checkbox, Flex, Group, Loader, MultiSelect, Select, Stack, Table, Text, TextInput, Title, UnstyledButton } from '@mantine/core'
import { useDebouncedValue } from '@mantine/hooks'
import { memo, useCallback, useEffect, useMemo, useState } from 'react'
import { useSearchParams } from 'react-router'
import { formatDate, formatMoney, formatSignedMoney, useOverview } from './accounts'
import { AiCategorization } from './AiCategorization'
import { api, useApi } from './api'
import { categoryFilterOptions, categoryOptions, useCategories, withoutSubcategories } from './categories'
import type { Transaction, TransactionList } from './transactions'

const pageSize = 200
/** The value in the category menus that is not a category's id. */
const uncategorized = 'uncategorized'

/** The filters, named alike in the address and in the backend's API. Only `accountId` can occur several times. */
const filterNames = [
  'search',
  'accountId',
  'from',
  'to',
  'pending',
  'categoryId',
  'withoutSubcategories',
  'uncategorized',
  'ai',
  'uncertain',
  'type',
] as const

/** The choices of the filter "Typ". Income and expenses are the same as in the monthly report. */
const typeOptions = [
  { value: 'income', label: 'Einnahmen' },
  { value: 'expense', label: 'Ausgaben' },
  { value: 'transfer', label: 'Umbuchungen' },
]

type FilterName = (typeof filterNames)[number]

/** The parameters of the order, named alike in the address and in the backend's API. */
const sortNames = ['sort', 'ascending'] as const

/** The columns that the backend can sort by. */
type SortColumn = 'date' | 'counterparty' | 'account' | 'category' | 'amount'

/**
 * Lists transactions and transfers. The user can filter and sort them, assign categories and merge two entries into a
 * transfer. The address holds the filters that are set and the order unless it is the default, newest first, so that a
 * reload or a bookmark shows the same list.
 *
 * @returns The page.
 */
export function TransactionsPage() {
  const { overview, error: accountsError } = useOverview()
  const [searchParams, setSearchParams] = useSearchParams()
  const { categories, error: categoriesError } = useCategories()
  const options = useMemo(() => categoryOptions(categories ?? []), [categories])
  const filterOptions = useMemo(() => categoryFilterOptions(categories ?? []), [categories])
  const accountOptions = overview?.accounts.map((account) => ({ value: String(account.id), label: account.name })) ?? []
  const [version, setVersion] = useState(0)
  const reload = useCallback(() => setVersion((current) => current + 1), [])
  const [limit, setLimit] = useState(pageSize)
  const [list, setList] = useState<TransactionList>()
  const [error, setError] = useState<string>()
  // Kept when the filter changes, because the two entries of a transfer may not match the same search.
  const [selected, setSelected] = useState<Transaction[]>([])
  const [actionError, setActionError] = useState<string>()
  const [busy, setBusy] = useState(false)
  const { data: uncertainOnes } = useApi<TransactionList>('/transactions?uncertain=true&limit=0', version)
  const { data: pendingOnes } = useApi<TransactionList>('/transactions?pending=true&limit=0', version)
  const { data: aiOnes } = useApi<TransactionList>('/transactions?ai=true&limit=0', version)

  const query = new URLSearchParams(
    [...searchParams].filter(([name, value]) => value && filterNames.some((filterName) => filterName === name)),
  )
  const filtered = query.size > 0
  for (const name of sortNames) {
    const value = searchParams.get(name)
    if (value) {
      query.set(name, value)
    }
  }
  query.set('limit', String(limit))
  const [debouncedQuery] = useDebouncedValue(query.toString(), 250)

  // Fetches from the backend. Not with useApi, because assigning a category changes the list before it is reloaded.
  useEffect(() => {
    // A slow answer must not replace the one to a newer query.
    let outdated = false
    api<TransactionList>(`/transactions?${debouncedQuery}`)
      .then((result) => {
        if (!outdated) {
          setList(result)
          setError(undefined)
        }
      })
      .catch((e: Error) => {
        if (!outdated) {
          setError(e.message)
        }
      })
    return () => {
      outdated = true
    }
  }, [debouncedQuery, version])

  /**
   * Reads a filter that has at most one value.
   *
   * @param name - The filter.
   * @returns Its value, empty if it is not set.
   */
  const filterValue = (name: FilterName) => searchParams.get(name) ?? ''

  /**
   * Changes some of the filters or the order and shows the first entries again. Replaces the history entry, so that one Back leaves
   * the page.
   *
   * @param change - The new values of the parameters to change. Empty ones are removed from the address.
   */
  function changeFilter(change: Partial<Record<FilterName | (typeof sortNames)[number], string | string[]>>) {
    const next = new URLSearchParams(searchParams)
    for (const [name, values] of Object.entries(change)) {
      next.delete(name)
      for (const value of [values].flat()) {
        if (value) {
          next.append(name, value)
        }
      }
    }
    setSearchParams(next, { replace: true })
    setLimit(pageSize)
  }

  /**
   * Sorts by a column, or reverses the order if the list is already sorted by it. A new column starts with the smallest
   * value, so with the largest expense, but dates start with the newest.
   *
   * @param column - The column whose heading was clicked.
   */
  function sortBy(column: SortColumn) {
    const upwards = column === sortedColumn ? !ascending : column !== 'date'
    changeFilter({ sort: column === 'date' ? '' : column, ascending: upwards ? 'true' : '' })
  }

  /**
   * Filters by the chosen entry of the category menu.
   *
   * @param value - A category's id, possibly with {@link withoutSubcategories}, {@link uncategorized}, or null for all.
   */
  function filterByCategory(value: string | null) {
    const parentAlone = value?.endsWith(withoutSubcategories)
    changeFilter({
      categoryId: value === null || value === uncategorized ? '' : value.replace(withoutSubcategories, ''),
      withoutSubcategories: parentAlone ? 'true' : '',
      uncategorized: value === uncategorized ? 'true' : '',
    })
  }

  /**
   * Replaces the selection.
   *
   * @param entries - The entries to select.
   */
  function select(entries: Transaction[]) {
    setSelected(entries)
    setActionError(undefined)
  }

  /**
   * Saves the user's choice for some transactions. Stops at the first error and shows it.
   *
   * @param ids - The transactions.
   * @param categoryId - The category, or null for none.
   * @returns Whether all of them were saved.
   */
  const assign = useCallback(
    async (ids: number[], categoryId: number | null) => {
      setActionError(undefined)
      try {
        // shortcut: one request per transaction, add a bulk endpoint when users assign hundreds at once.
        for (const id of ids) {
          await api(`/transactions/${id}/category`, 'PUT', { categoryId })
          setList(
            (current) =>
              current && {
                ...current,
                transactions: current.transactions.map((entry) =>
                  entry.id === id ? { ...entry, categoryId, confidence: null, uncertain: false } : entry,
                ),
              },
          )
        }
        return true
      } catch (e) {
        setActionError((e as Error).message)
        return false
      } finally {
        reload()
      }
    },
    [reload],
  )

  /**
   * Assigns a category to the selected transactions and then clears the selection. Transfers cannot have one.
   *
   * @param value - The chosen value of the category menu.
   */
  async function assignSelected(value: string | null) {
    if (value === null) {
      return
    }
    setBusy(true)
    if (await assign(assignable.map((entry) => entry.id), value === uncategorized ? null : Number(value))) {
      setSelected([])
    }
    setBusy(false)
  }

  /** Merges the two selected entries into one transfer, or shows why that is not possible. */
  async function merge() {
    setBusy(true)
    try {
      await api('/transactions/merge', 'POST', { ids: selected.map((entry) => entry.id) })
      select([])
      reload()
    } catch (e) {
      setActionError((e as Error).message)
    } finally {
      setBusy(false)
    }
  }

  const sortedColumn = searchParams.get('sort') || 'date'
  const ascending = searchParams.get('ascending') === 'true'
  /** What all sortable headings have in common. */
  const order = { sortedColumn, ascending, onSort: sortBy }
  const chosenCategory =
    filterValue('categoryId') + (filterValue('withoutSubcategories') === 'true' ? withoutSubcategories : '')
  const errorText = error ?? accountsError ?? categoriesError
  const selectedIds = new Set(selected.map((entry) => entry.id))
  const assignable = selected.filter((entry) => entry.transferAccountName === null)
  const shownSelected = list?.transactions.filter((entry) => selectedIds.has(entry.id)).length ?? 0
  const allSelected = shownSelected > 0 && shownSelected === list?.transactions.length

  return (
    <Stack gap={28}>
      <Group justify="space-between">
        <Title order={1}>Umsätze</Title>
        <AiCategorization onFinished={reload} />
      </Group>
      <Stack gap={16}>
        <Flex wrap="wrap" gap={16}>
          <TextInput
            flex="2 1 240px"
            label="Suche"
            type="search"
            placeholder="Gegenüber, Zweck oder IBAN"
            value={filterValue('search')}
            onChange={(event) => changeFilter({ search: event.currentTarget.value })}
          />
          <MultiSelect
            flex="1 1 150px"
            label="Konto"
            placeholder={searchParams.has('accountId') ? undefined : 'Alle Konten'}
            data={accountOptions}
            // Mantine would show the bare ids of accounts that are not loaded yet.
            value={accountOptions.map(({ value }) => value).filter((id) => searchParams.getAll('accountId').includes(id))}
            onChange={(accountId) => changeFilter({ accountId })}
            clearable
          />
          <Select
            flex="1 1 170px"
            label="Kategorie"
            placeholder="Alle Kategorien"
            data={[{ value: uncategorized, label: 'Ohne Kategorie' }, ...filterOptions]}
            value={filterValue('uncategorized') ? uncategorized : chosenCategory || null}
            onChange={filterByCategory}
            searchable
            clearable
          />
          <Select
            flex="1 1 150px"
            label="Typ"
            placeholder="Alle Typen"
            data={typeOptions}
            value={filterValue('type') || null}
            onChange={(type) => changeFilter({ type: type ?? '' })}
            clearable
          />
          {/* Wraps as a pair, so that neither date stands alone on a line. */}
          <Flex flex="2 1 306px" gap={16}>
            <TextInput
              flex="1 1 145px"
              label="Von"
              type="date"
              value={filterValue('from')}
              onChange={(event) => changeFilter({ from: event.currentTarget.value })}
            />
            <TextInput
              flex="1 1 145px"
              label="Bis"
              type="date"
              value={filterValue('to')}
              onChange={(event) => changeFilter({ to: event.currentTarget.value })}
            />
          </Flex>
        </Flex>
        <Group gap={10}>
          {(
            [
              { name: 'uncertain', label: 'Nur unsichere', count: uncertainOnes?.total },
              { name: 'pending', label: 'Nur vorgemerkte', count: pendingOnes?.total },
              { name: 'ai', label: 'Nur von der KI zugeordnete', count: aiOnes?.total },
            ] as const
          ).map(({ name, label, count }) => (
            <Button
              key={name}
              variant="default"
              aria-pressed={filterValue(name) !== ''}
              onClick={() => changeFilter({ [name]: filterValue(name) ? '' : 'true' })}
            >
              {label}
              <Text span c="dimmed" ml={8}>
                {count}
              </Text>
            </Button>
          ))}
          {filtered && (
            <Button variant="subtle" onClick={() => changeFilter(Object.fromEntries(filterNames.map((name) => [name, ''])))}>
              Filter zurücksetzen
            </Button>
          )}
        </Group>
      </Stack>
      {errorText && <Alert color="red">{errorText}</Alert>}
      {!list && !error && <Loader aria-label="Wird geladen" />}
      {list && (
        <Stack component="section" aria-label="Umsatzliste" gap={8}>
          <Stack
            gap="xs"
            mih={60}
            justify="center"
            pos="sticky"
            top={0}
            bg="var(--mantine-color-body)"
            style={{ zIndex: 2 }}
          >
            {actionError && <Alert color="red">{actionError}</Alert>}
            {selected.length === 0 ? (
              <Text c="dimmed" role="status">
                {list.total === 1 ? '1 Umsatz' : `${list.total} Umsätze`}
              </Text>
            ) : (
              <Group gap={12} p="8px 8px 8px 16px" bg="var(--accent-soft)" style={{ borderRadius: 10 }}>
                <Text fw={700} role="status">
                  {selected.length} ausgewählt
                </Text>
                {assignable.length > 0 && (
                  <Select
                    aria-label="Kategorie für ausgewählte Umsätze"
                    w={220}
                    placeholder="Kategorie zuweisen"
                    nothingFoundMessage="Keine Kategorie gefunden"
                    data={[{ value: uncategorized, label: 'Ohne Kategorie' }, ...options]}
                    value={null}
                    onChange={assignSelected}
                    disabled={busy}
                    searchable
                  />
                )}
                {selected.length === 2 && (
                  <Button variant="default" onClick={merge} disabled={busy}>
                    Zu einer Umbuchung zusammenführen
                  </Button>
                )}
                <Button variant="subtle" onClick={() => select([])} disabled={busy}>
                  Auswahl aufheben
                </Button>
                {assignable.length > 0 && assignable.length < selected.length && (
                  <Text size="xs">Umbuchungen bekommen keine Kategorie.</Text>
                )}
                {/* One of the two may not match the current filter. */}
                {selected.length === 2 && (
                  <Text size="xs" w="100%">
                    {describe(selected[0])}
                    <br />
                    {describe(selected[1])}
                  </Text>
                )}
              </Group>
            )}
          </Stack>
          {list.total === 0 ? (
            <Text py={32}>Kein Umsatz passt zu diesen Filtern. Ändere die Suche oder setze die Filter zurück.</Text>
          ) : (
            <Table.ScrollContainer minWidth={900}>
              <Table>
                <Table.Thead>
                  <Table.Tr>
                    <Table.Th w="4%">
                      <Checkbox
                        aria-label="Alle auswählen"
                        checked={allSelected}
                        indeterminate={shownSelected > 0 && !allSelected}
                        disabled={busy}
                        onChange={(event) => select(event.currentTarget.checked ? list.transactions : [])}
                      />
                    </Table.Th>
                    <SortableHeading w="11%" column="date" label="Datum" {...order} />
                    <SortableHeading w="27%" column="counterparty" label="Gegenüber und Zweck" {...order} />
                    <SortableHeading w="11%" column="account" label="Konto" {...order} />
                    <SortableHeading w="35%" column="category" label="Kategorie" {...order} />
                    <SortableHeading w="12%" column="amount" label="Betrag" className="amount" {...order} />
                  </Table.Tr>
                </Table.Thead>
                <Table.Tbody>
                  {list.transactions.map((transaction) => (
                    <Table.Tr key={transaction.id}>
                      <Table.Td>
                        <Checkbox
                          aria-label={`Auswählen: ${describe(transaction)}`}
                          checked={selectedIds.has(transaction.id)}
                          disabled={busy}
                          onChange={(event) =>
                            select(
                              event.currentTarget.checked
                                ? [...selected, transaction]
                                : selected.filter((entry) => entry.id !== transaction.id),
                            )
                          }
                        />
                      </Table.Td>
                      <Table.Td c="dimmed">{formatDate(transaction.bookingDate)}</Table.Td>
                      <Table.Th scope="row">
                        <Text fw={600}>{nameOf(transaction)}</Text>
                        <Text size="xs" c="dimmed">
                          {transaction.purpose}
                        </Text>
                      </Table.Th>
                      <Table.Td c="dimmed">{accountsOf(transaction)}</Table.Td>
                      <Table.Td>
                        {transaction.transferAccountName === null ? (
                          <Categorization transaction={transaction} options={options} onAssign={assign} />
                        ) : transaction.halfKnown ? (
                          <Badge>Unvollständige Umbuchung</Badge>
                        ) : (
                          <Text c="dimmed">Keine Kategorie</Text>
                        )}
                      </Table.Td>
                      <Table.Td className="amount">
                        <Text fw={transaction.amountHasSign && transaction.amount > 0 ? 750 : 500}>{amountOf(transaction)}</Text>
                        {transaction.pending && (
                          <Text size="xs" c="dimmed">
                            Vorgemerkt
                          </Text>
                        )}
                      </Table.Td>
                    </Table.Tr>
                  ))}
                </Table.Tbody>
              </Table>
            </Table.ScrollContainer>
          )}
          {list.transactions.length < list.total && (
            <Group>
              <Text c="dimmed">
                {list.transactions.length} von {list.total} Umsätzen
              </Text>
              <Button variant="default" onClick={() => setLimit(limit + pageSize)}>
                Weitere anzeigen
              </Button>
            </Group>
          )}
        </Stack>
      )}
    </Stack>
  )
}

/** The content of a {@link SortableHeading}. */
interface SortableHeadingProps {
  column: SortColumn
  label: string
  /** The width of the column. */
  w: string
  className?: string
  /** The column by which the list is sorted now. */
  sortedColumn: string
  /** Whether the smallest value comes first now. */
  ascending: boolean
  /** Sorts by a column, or reverses the order if it is the current one. */
  onSort: (column: SortColumn) => void
}

/**
 * The heading of a column that sorts the list when it is clicked.
 *
 * @param props - The column, the current order and how to change it.
 * @returns The heading, with an arrow and the direction for screen readers if the list is sorted by this column.
 */
function SortableHeading({ column, label, w, className, sortedColumn, ascending, onSort }: SortableHeadingProps) {
  const sorted = column === sortedColumn
  return (
    <Table.Th w={w} className={className} aria-sort={sorted ? (ascending ? 'ascending' : 'descending') : undefined}>
      <UnstyledButton className="sortButton" onClick={() => onSort(column)}>
        {label}
        {sorted && <span aria-hidden="true">{ascending ? ' ↑' : ' ↓'}</span>}
      </UnstyledButton>
    </Table.Th>
  )
}

/**
 * Names an entry as its row does.
 *
 * @param entry - The transaction or transfer.
 * @returns The counterparty, or "Umbuchung" for a transfer.
 */
const nameOf = (entry: Transaction) => (entry.transferAccountName === null ? entry.counterparty : 'Umbuchung')

/**
 * Names the accounts of an entry.
 *
 * @param entry - The transaction or transfer.
 * @returns The account, or both accounts of a transfer with the sender first.
 */
const accountsOf = (entry: Transaction) =>
  entry.transferAccountName === null ? entry.accountName : `${entry.senderName} an ${entry.recipientName}`

/**
 * Formats the amount of an entry.
 *
 * @param entry - The transaction or transfer.
 * @returns The amount with its sign, or without one for a transfer that is not seen from one of its accounts.
 */
const amountOf = (entry: Transaction) =>
  entry.amountHasSign ? formatSignedMoney(entry.amount) : formatMoney(Math.abs(entry.amount))

/**
 * Describes an entry in one line.
 *
 * @param entry - The transaction or transfer.
 * @returns Its date, accounts, purpose and amount.
 */
const describe = (entry: Transaction) =>
  [
    formatDate(entry.bookingDate),
    `${accountsOf(entry)} – ${nameOf(entry)}`,
    entry.purpose,
    amountOf(entry),
  ].join(' · ')

/** The content of a {@link Categorization}. */
interface CategorizationProps {
  transaction: Transaction
  /** The categories to choose from, as in a Mantine select. */
  options: { value: string; label: string }[]
  /** Saves a category for some transactions. Must not reject. */
  onAssign: (ids: number[], categoryId: number | null) => Promise<boolean>
}

/**
 * Shows the category of a transaction and how sure the AI was. A new choice is saved immediately. Memoized, because
 * typing in the search would otherwise render hundreds of them.
 *
 * @param props - The transaction, the possible categories and how to save one.
 * @returns The category menu and, if the AI is uncertain, a button that confirms its choice.
 */
const Categorization = memo(function Categorization({ transaction, options, onAssign }: CategorizationProps) {
  const [busy, setBusy] = useState(false)
  const { id, categoryId, confidence, uncertain, counterparty } = transaction

  /**
   * Saves a category as the user's own choice.
   *
   * @param chosen - The category's id, or null for none.
   */
  async function save(chosen: number | null) {
    setBusy(true)
    await onAssign([id], chosen)
    setBusy(false)
  }

  return (
    <Group gap={8} wrap="nowrap">
      <Select
        aria-label={`Kategorie für ${counterparty}`}
        w={172}
        flex="none"
        placeholder="Ohne Kategorie"
        nothingFoundMessage="Keine Kategorie gefunden"
        data={options}
        value={categoryId === null ? null : String(categoryId)}
        onChange={(value) => save(value === null ? null : Number(value))}
        disabled={busy}
        searchable
        clearable
      />
      {uncertain ? (
        <>
          <Badge color="orange">{confidence} % sicher</Badge>
          <Button
            variant="subtle"
            onClick={() => save(categoryId)}
            disabled={busy}
            aria-label={`Kategorie für ${counterparty} bestätigen: Passt`}
          >
            Passt
          </Button>
        </>
      ) : (
        confidence !== null && (
          <Text size="xs" c="dimmed">
            KI, {confidence} %
          </Text>
        )
      )}
    </Group>
  )
})
