import { Alert, Button, Group, Loader, Modal, NumberInput, Stack, Table, Text, TextInput, Title } from '@mantine/core'
import { useEffect, useState, type FormEvent } from 'react'
import { formatDate, formatIban, formatMoney, useOverview, type Account } from './accounts'
import { api } from './api'
import { BalanceGapWarning } from './BalanceGapWarning'

type Action = { kind: 'create' } | { kind: 'rename' | 'balance'; account: Account }

export function AccountsPage() {
  const { overview, error, reload } = useOverview()
  const [action, setAction] = useState<Action>()
  const [deleting, setDeleting] = useState<Account>()

  return (
    <Stack>
      <Group justify="space-between">
        <Title order={2}>Konten</Title>
        <Button onClick={() => setAction({ kind: 'create' })}>Konto anlegen</Button>
      </Group>
      {error && <Alert color="red">{error}</Alert>}
      {!overview && !error && <Loader aria-label="Wird geladen" />}
      {overview?.accounts.length === 0 && <Text>Du hast noch keine Konten.</Text>}
      {overview?.accounts.map((account) => (
        <BalanceGapWarning key={account.id} accountName={account.name} gaps={account.balanceGaps} />
      ))}
      {overview && overview.accounts.length > 0 && (
        <Table.ScrollContainer minWidth={820}>
          <Table>
            <Table.Thead>
              <Table.Tr>
                <Table.Th>Name</Table.Th>
                <Table.Th>IBAN</Table.Th>
                <Table.Th>Neuester gemeldeter Kontostand</Table.Th>
                <Table.Th aria-label="Aktionen" />
              </Table.Tr>
            </Table.Thead>
            <Table.Tbody>
              {overview.accounts.map((account) => (
                <Table.Tr key={account.id}>
                  <Table.Td>{account.name}</Table.Td>
                  <Table.Td>{account.iban ? formatIban(account.iban) : '–'}</Table.Td>
                  <Table.Td>
                    {formatMoney(account.reportedBalance)} am {formatDate(account.reportedDate)}
                  </Table.Td>
                  <Table.Td>
                    <Group justify="flex-end" gap="xs" wrap="nowrap">
                      <Button size="xs" variant="default" onClick={() => setAction({ kind: 'rename', account })}>
                        Umbenennen
                      </Button>
                      <Button size="xs" variant="default" onClick={() => setAction({ kind: 'balance', account })}>
                        Kontostand melden
                      </Button>
                      <Button size="xs" variant="outline" color="red" onClick={() => setDeleting(account)}>
                        Löschen
                      </Button>
                    </Group>
                  </Table.Td>
                </Table.Tr>
              ))}
            </Table.Tbody>
          </Table>
        </Table.ScrollContainer>
      )}
      {action && <ActionModal action={action} onClose={() => setAction(undefined)} onSaved={reload} />}
      {deleting && <DeleteModal account={deleting} onClose={() => setDeleting(undefined)} onDeleted={reload} />}
    </Stack>
  )
}

function DeleteModal({ account, onClose, onDeleted }: { account: Account; onClose: () => void; onDeleted: () => Promise<void> }) {
  const [counts, setCounts] = useState<{ transactions: number; transfers: number }>()
  const [error, setError] = useState<string>()
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    api<{ transactions: number; transfers: number }>(`/accounts/${account.id}/deletion`)
      .then(setCounts)
      .catch((e: Error) => setError(e.message))
  }, [account.id])

  async function confirm() {
    setBusy(true)
    setError(undefined)
    try {
      await api(`/accounts/${account.id}`, 'DELETE')
      await onDeleted()
      onClose()
    } catch (e) {
      setError((e as Error).message)
      setBusy(false)
    }
  }

  return (
    <Modal opened onClose={onClose} title={`Konto „${account.name}“ löschen?`} closeButtonProps={{ 'aria-label': 'Schließen' }}>
      <Stack>
        {!counts && !error && <Loader aria-label="Wird geladen" />}
        {counts && (
          <>
            <Text>
              {counts.transactions === 1 ? '1 Umsatz wird' : `${counts.transactions} Umsätze werden`} gelöscht.
            </Text>
            <Text>
              {counts.transfers === 1
                ? '1 Umbuchung wird zu einem Umsatz ohne Kategorie auf dem anderen Konto.'
                : `${counts.transfers} Umbuchungen werden zu Umsätzen ohne Kategorie auf dem jeweils anderen Konto.`}{' '}
              Die Kontostände der anderen Konten ändern sich nicht.
            </Text>
            <Text>Auch die gemeldeten Kontostände werden gelöscht. Das lässt sich nicht rückgängig machen.</Text>
          </>
        )}
        {error && <Alert color="red">{error}</Alert>}
        <Group justify="flex-end">
          <Button variant="default" onClick={onClose}>
            Abbrechen
          </Button>
          <Button color="red" onClick={confirm} loading={busy} disabled={!counts}>
            Konto löschen
          </Button>
        </Group>
      </Stack>
    </Modal>
  )
}

const titles = { create: 'Konto anlegen', rename: 'Konto umbenennen', balance: 'Kontostand melden' }

function ActionModal({ action, onClose, onSaved }: { action: Action; onClose: () => void; onSaved: () => Promise<void> }) {
  // The Swedish format is the ISO date, here in the user's time zone.
  const today = new Date().toLocaleDateString('sv-SE')
  const [name, setName] = useState(action.kind === 'rename' ? action.account.name : '')
  const [iban, setIban] = useState('')
  const [balance, setBalance] = useState<number | string>('')
  const [balanceDate, setBalanceDate] = useState(today)
  const [error, setError] = useState<string>()
  const [busy, setBusy] = useState(false)

  function send() {
    const reported = { balance: parseFloat(String(balance)), balanceDate }
    switch (action.kind) {
      case 'create':
        return api('/accounts', 'POST', { name, iban, ...reported })
      case 'rename':
        return api(`/accounts/${action.account.id}`, 'PUT', { name })
      case 'balance':
        return api(`/accounts/${action.account.id}/balances`, 'POST', reported)
    }
  }

  async function submit(event: FormEvent) {
    event.preventDefault()
    setBusy(true)
    setError(undefined)
    try {
      await send()
      await onSaved()
      onClose()
    } catch (e) {
      setError((e as Error).message)
      setBusy(false)
    }
  }

  return (
    <Modal opened onClose={onClose} title={titles[action.kind]} closeButtonProps={{ 'aria-label': 'Schließen' }}>
      <Stack component="form" onSubmit={submit}>
        {action.kind === 'balance' ? (
          <Text>
            {action.account.name}: Es gilt der Kontostand mit dem neuesten Datum. Ein weiterer für dasselbe Datum ersetzt
            den bisherigen.
          </Text>
        ) : (
          <TextInput
            label="Name"
            value={name}
            onChange={(event) => setName(event.currentTarget.value)}
            maxLength={100}
            required
            data-autofocus
          />
        )}
        {action.kind === 'create' && (
          <TextInput
            label="IBAN"
            description="Optional. Ohne IBAN sind für das Konto keine Importe und keine automatischen Umbuchungen möglich."
            value={iban}
            onChange={(event) => setIban(event.currentTarget.value)}
          />
        )}
        {action.kind !== 'rename' && (
          <>
            <NumberInput
              label="Gemeldeter Kontostand"
              value={balance}
              onChange={setBalance}
              decimalSeparator=","
              thousandSeparator="."
              decimalScale={2}
              suffix=" €"
              hideControls
              required
              data-autofocus={action.kind === 'balance' || undefined}
            />
            <TextInput
              label="Datum"
              type="date"
              value={balanceDate}
              onChange={(event) => setBalanceDate(event.currentTarget.value)}
              max={today}
              required
            />
          </>
        )}
        {error && <Alert color="red">{error}</Alert>}
        <Button type="submit" loading={busy}>
          Speichern
        </Button>
      </Stack>
    </Modal>
  )
}
