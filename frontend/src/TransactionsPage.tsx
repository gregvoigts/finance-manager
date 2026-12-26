import { Alert, Badge, Button, Checkbox, Group, Loader, Paper, Select, Stack, Table, Text, TextInput, Title } from '@mantine/core'
import { useDebouncedValue } from '@mantine/hooks'
import { memo, useCallback, useEffect, useMemo, useState } from 'react'
import { formatDate, formatMoney, useOverview } from './accounts'
import { AiCategorization } from './AiCategorization'
import { api } from './api'
import { categoryOptions, useCategories } from './categories'

interface Transaction {
  id: number
  accountName: string
  /** The other account of a transfer, null for a transaction. */
  transferAccountName: string | null
  /** A transfer that only one of its accounts' statements has shown so far. */
  halfKnown: boolean
  bookingDate: string
  counterparty: string
  purpose: string
  amount: number
  pending: boolean
  /** Always null for a transfer. */
  categoryId: number | null
  /** In percent. Null unless the AI set the category. */
  confidence: number | null
  /** The confidence is below the user's threshold. */
  uncertain: boolean
}

interface TransactionList {
  transactions: Transaction[]
  total: number
}

const pageSize = 200
/** The value of the category filter that is not a category's id. */
const uncategorized = 'uncategorized'

export function TransactionsPage() {
  const { overview, error: accountsError } = useOverview()
  const [filter, setFilter] = useState({
    search: '',
    accountId: '',
    from: '',
    to: '',
    pending: '',
    categoryId: '',
    uncategorized: '',
    ai: '',
    uncertain: '',
  })
  const { categories, error: categoriesError } = useCategories()
  const options = useMemo(() => categoryOptions(categories ?? []), [categories])
  const [version, setVersion] = useState(0)
  const reload = useCallback(() => setVersion((current) => current + 1), [])
  const [limit, setLimit] = useState(pageSize)
  const [list, setList] = useState<TransactionList>()
  const [error, setError] = useState<string>()
  // Kept when the filter changes, because the two entries may not match the same search.
  const [selected, setSelected] = useState<Transaction[]>([])
  const [mergeError, setMergeError] = useState<string>()
  const [merging, setMerging] = useState(false)

  const query = new URLSearchParams(Object.entries(filter).filter(([, value]) => value))
  query.set('limit', String(limit))
  const [debouncedQuery] = useDebouncedValue(query.toString(), 250)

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

  function changeFilter(change: Partial<typeof filter>) {
    setFilter((current) => ({ ...current, ...change }))
    setLimit(pageSize)
  }

  function select(entries: Transaction[]) {
    setSelected(entries)
    setMergeError(undefined)
  }

  async function merge() {
    setMerging(true)
    try {
      await api('/transactions/merge', 'POST', { ids: selected.map((entry) => entry.id) })
      select([])
      reload()
    } catch (e) {
      setMergeError((e as Error).message)
    } finally {
      setMerging(false)
    }
  }

  const errorText = error ?? accountsError ?? categoriesError

  return (
    <Stack>
      <Title order={2}>Umsätze</Title>
      <AiCategorization onFinished={reload} />
      <Group align="flex-end">
        <TextInput
          label="Suche"
          type="search"
          placeholder="Gegenüber, Zweck oder IBAN"
          value={filter.search}
          onChange={(event) => changeFilter({ search: event.currentTarget.value })}
        />
        <Select
          label="Konto"
          placeholder="Alle Konten"
          data={overview?.accounts.map((account) => ({ value: String(account.id), label: account.name })) ?? []}
          value={filter.accountId || null}
          onChange={(accountId) => changeFilter({ accountId: accountId ?? '' })}
          clearable
        />
        <TextInput
          label="Von"
          type="date"
          value={filter.from}
          onChange={(event) => changeFilter({ from: event.currentTarget.value })}
        />
        <TextInput
          label="Bis"
          type="date"
          value={filter.to}
          onChange={(event) => changeFilter({ to: event.currentTarget.value })}
        />
        <Select
          label="Kategorie"
          placeholder="Alle Kategorien"
          data={[{ value: uncategorized, label: 'Ohne Kategorie' }, ...options]}
          value={filter.uncategorized ? uncategorized : filter.categoryId || null}
          onChange={(value) =>
            changeFilter(
              value === uncategorized
                ? { categoryId: '', uncategorized: 'true' }
                : { categoryId: value ?? '', uncategorized: '' },
            )
          }
          searchable
          clearable
        />
        <Checkbox
          label="Nur vorgemerkte"
          checked={filter.pending !== ''}
          onChange={(event) => changeFilter({ pending: event.currentTarget.checked ? 'true' : '' })}
          mb={8}
        />
        <Checkbox
          label="Nur von der KI zugeordnete"
          checked={filter.ai !== ''}
          onChange={(event) => changeFilter({ ai: event.currentTarget.checked ? 'true' : '' })}
          mb={8}
        />
        <Checkbox
          label="Nur unsichere"
          checked={filter.uncertain !== ''}
          onChange={(event) => changeFilter({ uncertain: event.currentTarget.checked ? 'true' : '' })}
          mb={8}
        />
      </Group>
      {errorText && <Alert color="red">{errorText}</Alert>}
      {!list && !error && <Loader aria-label="Wird geladen" />}
      {list?.total === 0 && <Text>Keine Umsätze gefunden.</Text>}
      {list && list.total > 0 && (
        <>
          <Table.ScrollContainer minWidth={900}>
            <Table>
              <Table.Thead>
                <Table.Tr>
                  <Table.Th aria-label="Auswahl" />
                  <Table.Th>Buchungsdatum</Table.Th>
                  <Table.Th>Konto</Table.Th>
                  <Table.Th>Gegenüber</Table.Th>
                  <Table.Th>Verwendungszweck</Table.Th>
                  <Table.Th>Kategorie</Table.Th>
                  <Table.Th ta="right">Betrag</Table.Th>
                </Table.Tr>
              </Table.Thead>
              <Table.Tbody>
                {list.transactions.map((transaction) => (
                  <Table.Tr key={transaction.id}>
                    <Table.Td>
                      <Checkbox
                        aria-label={`Auswählen: ${describe(transaction)}`}
                        checked={selected.some((entry) => entry.id === transaction.id)}
                        disabled={
                          merging || (selected.length === 2 && !selected.some((entry) => entry.id === transaction.id))
                        }
                        onChange={(event) =>
                          select(
                            event.currentTarget.checked
                              ? [...selected, transaction]
                              : selected.filter((entry) => entry.id !== transaction.id),
                          )
                        }
                      />
                    </Table.Td>
                    <Table.Td>{formatDate(transaction.bookingDate)}</Table.Td>
                    <Table.Td>{transaction.accountName}</Table.Td>
                    <Table.Td>
                      {transaction.transferAccountName ?? transaction.counterparty}
                      {transaction.transferAccountName !== null && (
                        <Badge color="blue" variant="light" size="sm" ml="xs">
                          {transaction.halfKnown ? 'unvollständige Umbuchung' : 'Umbuchung'}
                        </Badge>
                      )}
                      {transaction.pending && (
                        <Badge color="yellow" variant="light" size="sm" ml="xs">
                          vorgemerkt
                        </Badge>
                      )}
                    </Table.Td>
                    <Table.Td>{transaction.purpose}</Table.Td>
                    <Table.Td>
                      {transaction.transferAccountName === null && (
                        <CategorySelect
                          transactionId={transaction.id}
                          categoryId={transaction.categoryId}
                          options={options}
                          onSaved={reload}
                          onError={setError}
                        />
                      )}
                      {transaction.confidence !== null && (
                        <Badge color="grape" variant="light" size="sm" mt={4}>
                          KI, {transaction.confidence} %
                        </Badge>
                      )}
                      {transaction.uncertain && (
                        <Badge color="orange" variant="light" size="sm" mt={4} ml="xs">
                          unsicher
                        </Badge>
                      )}
                    </Table.Td>
                    <Table.Td ta="right" style={{ whiteSpace: 'nowrap' }}>
                      {formatMoney(transaction.amount)}
                    </Table.Td>
                  </Table.Tr>
                ))}
              </Table.Tbody>
            </Table>
          </Table.ScrollContainer>
          <Group>
            <Text size="sm" role="status">
              {list.transactions.length} von {list.total} Einträgen
            </Text>
            {list.transactions.length < list.total && (
              <Button variant="default" size="xs" onClick={() => setLimit(limit + pageSize)}>
                Weitere anzeigen
              </Button>
            )}
          </Group>
        </>
      )}
      {selected.length > 0 && (
        <Paper withBorder shadow="md" p="sm" pos="sticky" bottom={0} style={{ zIndex: 1 }}>
          <Stack gap="xs">
            {mergeError && <Alert color="red">{mergeError}</Alert>}
            {selected.map((entry) => (
              <Text key={entry.id} size="sm">
                {describe(entry)}
              </Text>
            ))}
            <Group>
              <Button size="xs" onClick={merge} loading={merging} disabled={selected.length !== 2}>
                Zu einer Umbuchung zusammenführen
              </Button>
              <Button size="xs" variant="default" onClick={() => select([])} disabled={merging}>
                Auswahl aufheben
              </Button>
              {selected.length === 1 && <Text size="sm">Wähle noch einen zweiten Eintrag aus.</Text>}
            </Group>
          </Stack>
        </Paper>
      )}
    </Stack>
  )
}

const describe = (entry: Transaction) =>
  [
    formatDate(entry.bookingDate),
    `${entry.accountName} – ${entry.transferAccountName ?? entry.counterparty}`,
    entry.purpose,
    formatMoney(entry.amount),
  ].join(' · ')

/** Saves the choice immediately. Memoized, because typing in the search would otherwise render hundreds of them. */
const CategorySelect = memo(function CategorySelect({
  transactionId,
  categoryId,
  options,
  onSaved,
  onError,
}: {
  transactionId: number
  categoryId: number | null
  options: { value: string; label: string }[]
  onSaved: () => void
  onError: (message: string) => void
}) {
  const [saved, setSaved] = useState(categoryId)
  const [busy, setBusy] = useState(false)
  useEffect(() => setSaved(categoryId), [categoryId])

  async function save(value: string | null) {
    const chosen = value ? Number(value) : null
    setBusy(true)
    try {
      await api(`/transactions/${transactionId}/category`, 'PUT', { categoryId: chosen })
      setSaved(chosen)
      onSaved()
    } catch (e) {
      onError((e as Error).message)
    } finally {
      setBusy(false)
    }
  }

  return (
    <Select
      aria-label="Kategorie"
      size="xs"
      miw={160}
      placeholder="Ohne Kategorie"
      nothingFoundMessage="Keine Kategorie gefunden"
      data={options}
      value={saved === null ? null : String(saved)}
      onChange={save}
      disabled={busy}
      searchable
      clearable
    />
  )
})
