import { Alert, Badge, Button, Checkbox, Group, Loader, Select, Stack, Table, Text, TextInput, Title } from '@mantine/core'
import { useDebouncedValue } from '@mantine/hooks'
import { useEffect, useState } from 'react'
import { formatDate, formatMoney, useOverview } from './accounts'
import { api } from './api'

interface Transaction {
  id: number
  accountName: string
  /** The other account of a transfer, null for a transaction. */
  transferAccountName: string | null
  bookingDate: string
  counterparty: string
  purpose: string
  amount: number
  pending: boolean
}

interface TransactionList {
  transactions: Transaction[]
  total: number
}

const pageSize = 200

export function TransactionsPage() {
  const { overview, error: accountsError } = useOverview()
  const [filter, setFilter] = useState({ search: '', accountId: '', from: '', to: '', pending: '' })
  const [limit, setLimit] = useState(pageSize)
  const [list, setList] = useState<TransactionList>()
  const [error, setError] = useState<string>()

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
  }, [debouncedQuery])

  function changeFilter(change: Partial<typeof filter>) {
    setFilter((current) => ({ ...current, ...change }))
    setLimit(pageSize)
  }

  return (
    <Stack>
      <Title order={2}>Umsätze</Title>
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
        <Checkbox
          label="Nur vorgemerkte"
          checked={filter.pending !== ''}
          onChange={(event) => changeFilter({ pending: event.currentTarget.checked ? 'true' : '' })}
          mb={8}
        />
      </Group>
      {(error ?? accountsError) && <Alert color="red">{error ?? accountsError}</Alert>}
      {!list && !error && <Loader aria-label="Wird geladen" />}
      {list?.total === 0 && <Text>Keine Umsätze gefunden.</Text>}
      {list && list.total > 0 && (
        <>
          <Table.ScrollContainer minWidth={720}>
            <Table>
              <Table.Thead>
                <Table.Tr>
                  <Table.Th>Buchungsdatum</Table.Th>
                  <Table.Th>Konto</Table.Th>
                  <Table.Th>Gegenüber</Table.Th>
                  <Table.Th>Verwendungszweck</Table.Th>
                  <Table.Th ta="right">Betrag</Table.Th>
                </Table.Tr>
              </Table.Thead>
              <Table.Tbody>
                {list.transactions.map((transaction) => (
                  <Table.Tr key={transaction.id}>
                    <Table.Td>{formatDate(transaction.bookingDate)}</Table.Td>
                    <Table.Td>{transaction.accountName}</Table.Td>
                    <Table.Td>
                      {transaction.transferAccountName ?? transaction.counterparty}
                      {transaction.transferAccountName !== null && (
                        <Badge color="blue" variant="light" size="sm" ml="xs">
                          Umbuchung
                        </Badge>
                      )}
                      {transaction.pending && (
                        <Badge color="yellow" variant="light" size="sm" ml="xs">
                          vorgemerkt
                        </Badge>
                      )}
                    </Table.Td>
                    <Table.Td>{transaction.purpose}</Table.Td>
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
              {list.transactions.length} von {list.total} Umsätzen
            </Text>
            {list.transactions.length < list.total && (
              <Button variant="default" size="xs" onClick={() => setLimit(limit + pageSize)}>
                Weitere anzeigen
              </Button>
            )}
          </Group>
        </>
      )}
    </Stack>
  )
}
