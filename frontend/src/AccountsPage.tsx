import { Alert, Button, Flex, Group, Loader, Modal, NumberInput, Stack, Text, TextInput, Title } from '@mantine/core'
import { useEffect, useState, type FormEvent } from 'react'
import { formatDate, formatIban, formatMoney, useOverview, type Account } from './accounts'
import { api } from './api'
import { BalanceGapWarning } from './BalanceGapWarning'

/** What the user is currently doing with the accounts. */
type Action = { kind: 'create' } | { kind: 'rename' | 'balance'; account: Account }

/**
 * Lists the accounts with their IBANs and their newest reported balance. The user can create, rename and
 * delete them and report balances.
 *
 * @returns The page.
 */
export function AccountsPage() {
  const { overview, error, reload } = useOverview()
  const [action, setAction] = useState<Action>()
  const [deleting, setDeleting] = useState<Account>()
  const closeAction = () => setAction(undefined)

  return (
    <Stack gap={32}>
      <Group justify="space-between">
        <Title order={1}>Konten</Title>
        <Button onClick={() => setAction({ kind: 'create' })}>Konto anlegen</Button>
      </Group>
      {action?.kind === 'create' && <AccountForm action={action} onClose={closeAction} onSaved={reload} />}
      {error && <Alert color="red">{error}</Alert>}
      {!overview && !error && <Loader aria-label="Wird geladen" />}
      {overview?.accounts.length === 0 && <Text>Du hast noch keine Konten.</Text>}
      {overview?.accounts.map((account) => (
        <BalanceGapWarning key={account.id} accountName={account.name} gaps={account.balanceGaps} />
      ))}
      <div>
        {overview?.accounts.map((account) => (
          <Stack
            key={account.id}
            component="section"
            aria-label={account.name}
            gap={20}
            py={28}
            style={{ borderTop: '1px solid var(--line)' }}
          >
            <Group justify="space-between" align="flex-start" gap="12px 32px">
              <div>
                <Title order={2}>{account.name}</Title>
                {account.ibans.map((iban) => (
                  <Text key={iban} c="dimmed" lts="0.02em">
                    {formatIban(iban)}
                  </Text>
                ))}
                {account.ibans.length === 0 && (
                  <Text c="dimmed" lts="0.02em">
                    Ohne IBAN
                  </Text>
                )}
              </div>
              <Text component="div" ta="right" c="dimmed">
                <Text fz={26} fw={700} lh={1.2} lts="-0.02em" c="var(--mantine-color-text)">
                  {formatMoney(account.reportedBalance)}
                </Text>
                Zuletzt gemeldet am {formatDate(account.reportedDate)}
              </Text>
            </Group>
            {action?.kind === 'balance' && action.account.id === account.id ? (
              <AccountForm action={action} onClose={closeAction} onSaved={reload} />
            ) : (
              <Group gap={8}>
                <Button variant="default" onClick={() => setAction({ kind: 'balance', account })}>
                  Kontostand melden
                </Button>
                <Button variant="subtle" onClick={() => setAction({ kind: 'rename', account })}>
                  Umbenennen
                </Button>
                <Button variant="subtle" color="red" onClick={() => setDeleting(account)}>
                  Löschen
                </Button>
              </Group>
            )}
          </Stack>
        ))}
      </div>
      {action?.kind === 'rename' && (
        <Modal opened onClose={closeAction} title="Konto umbenennen" closeButtonProps={{ 'aria-label': 'Schließen' }}>
          <AccountForm action={action} onClose={closeAction} onSaved={reload} />
        </Modal>
      )}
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

const submitLabels = { create: 'Konto anlegen', rename: 'Speichern', balance: 'Kontostand melden' }

/** What an {@link AccountForm} is for. */
interface AccountFormProps {
  action: Action
  onClose: () => void
  /** Reloads the accounts. The form closes afterwards. */
  onSaved: () => Promise<void>
}

/**
 * The form that creates or renames an account or reports a balance.
 *
 * @param props - What to do, and what follows.
 * @returns The form with the fields that the action needs.
 */
function AccountForm({ action, onClose, onSaved }: AccountFormProps) {
  // The Swedish format is the ISO date, here in the user's time zone.
  const today = new Date().toLocaleDateString('sv-SE')
  const [name, setName] = useState(action.kind === 'rename' ? action.account.name : '')
  const [iban, setIban] = useState('')
  const [balance, setBalance] = useState<number | string>('')
  const [balanceDate, setBalanceDate] = useState(today)
  const [error, setError] = useState<string>()
  const [busy, setBusy] = useState(false)

  /**
   * Sends the input to the backend.
   *
   * @returns A promise that rejects with a message for the user if the input was not saved.
   */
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

  /**
   * Saves the input and closes the form, or shows why that failed.
   *
   * @param event - The form's submit event.
   */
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
    <Flex
      component="form"
      onSubmit={submit}
      wrap="wrap"
      gap={16}
      align="flex-end"
      className={action.kind === 'rename' ? undefined : 'panel'}
    >
      {action.kind !== 'balance' && (
        <TextInput
          flex="1 1 200px"
          label="Name"
          placeholder="z. B. Gemeinschaftskonto"
          value={name}
          onChange={(event) => setName(event.currentTarget.value)}
          maxLength={100}
          required
          autoFocus
          data-autofocus
        />
      )}
      {action.kind === 'create' && (
        <TextInput
          flex="2 1 280px"
          label="IBAN (optional)"
          placeholder="DE00 0000 0000 0000 0000 00"
          value={iban}
          onChange={(event) => setIban(event.currentTarget.value)}
          aria-describedby="account-hint"
        />
      )}
      {action.kind !== 'rename' && (
        <>
          <NumberInput
            flex="1 1 180px"
            label="Kontostand in Euro"
            placeholder="0,00"
            value={balance}
            onChange={setBalance}
            decimalSeparator=","
            thousandSeparator="."
            decimalScale={2}
            hideControls
            required
            autoFocus={action.kind === 'balance'}
          />
          <TextInput
            flex="1 1 180px"
            label="Stand vom"
            type="date"
            value={balanceDate}
            onChange={(event) => setBalanceDate(event.currentTarget.value)}
            max={today}
            required
          />
        </>
      )}
      <Button type="submit" loading={busy}>
        {submitLabels[action.kind]}
      </Button>
      <Button variant="subtle" onClick={onClose}>
        Abbrechen
      </Button>
      {action.kind !== 'rename' && (
        <Text id="account-hint" size="xs" c="dimmed" w="100%">
          {action.kind === 'create'
            ? 'Ohne IBAN sind für das Konto keine Importe und keine automatischen Umbuchungen möglich.'
            : 'Es gilt der Kontostand mit dem neuesten Datum. Ein weiterer für dasselbe Datum ersetzt den bisherigen.'}
        </Text>
      )}
      {error && (
        <Alert color="red" w="100%">
          {error}
        </Alert>
      )}
    </Flex>
  )
}
