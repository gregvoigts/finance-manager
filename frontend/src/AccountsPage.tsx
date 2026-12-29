import {
  Alert,
  Button,
  Flex,
  Group,
  List,
  Loader,
  Modal,
  NumberInput,
  Stack,
  Text,
  TextInput,
  Title,
} from '@mantine/core'
import { useEffect, useRef, useState, type FormEvent } from 'react'
import { formatDate, formatIban, formatMoney, useOverview, type Account } from './accounts'
import { api } from './api'
import { BalanceGapWarning } from './BalanceGapWarning'

/** What the user is currently doing with the accounts. */
type Action = { kind: 'create' } | { kind: 'rename' | 'balance'; account: Account }

/**
 * Lists the accounts with their IBANs and their newest reported balance. The user can create, rename and
 * delete them, add and remove IBANs and report balances.
 *
 * @returns The page.
 */
export function AccountsPage() {
  const { overview, error, reload } = useOverview()
  const [action, setAction] = useState<Action>()
  const [deleting, setDeleting] = useState<Account>()
  const [managedId, setManagedId] = useState<number>()
  // Looked up in the overview, so that the dialog shows the new state after a change.
  const managed = overview?.accounts.find((account) => account.id === managedId)

  /** Closes the form without saving. */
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
                <Button variant="subtle" onClick={() => setManagedId(account.id)}>
                  IBANs verwalten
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
      {/* Always rendered, because a dialog that is rendered open does not return the focus when it closes. */}
      <Modal
        opened={managed !== undefined}
        onClose={() => setManagedId(undefined)}
        title={managed && `IBANs von „${managed.name}“`}
        closeButtonProps={{ 'aria-label': 'Schließen' }}
        transitionProps={{ exitDuration: 0 }}
      >
        {managed && <IbanManager account={managed} loadError={error} onChanged={reload} />}
      </Modal>
      {deleting && <DeleteModal account={deleting} onClose={() => setDeleting(undefined)} onDeleted={reload} />}
    </Stack>
  )
}

/** What deleting an account changes. */
interface DeletionPreview {
  /** How many transactions are deleted. */
  transactions: number
  /** How many transfers become transactions of the other account. */
  transfers: number
}

/** Which account a {@link DeleteModal} is about. */
interface DeleteModalProps {
  account: Account
  onClose: () => void
  /** Loads the accounts again. The dialog closes afterwards. */
  onDeleted: () => Promise<void>
}

/**
 * Asks whether to delete an account and says what is lost. Deleting is possible only once that is loaded.
 *
 * @param props - The account and what follows.
 * @returns The open dialog.
 */
function DeleteModal({ account, onClose, onDeleted }: DeleteModalProps) {
  const [counts, setCounts] = useState<DeletionPreview>()
  const [error, setError] = useState<string>()
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    let outdated = false
    api<DeletionPreview>(`/accounts/${account.id}/deletion`)
      .then((preview) => {
        if (!outdated) {
          setCounts(preview)
        }
      })
      .catch((failure: Error) => {
        if (!outdated) {
          setError(failure.message)
        }
      })
    return () => {
      outdated = true
    }
  }, [account.id])

  /** Deletes the account and closes the dialog, or shows why that failed. */
  async function confirm() {
    setBusy(true)
    setError(undefined)
    try {
      await api(`/accounts/${account.id}`, 'DELETE')
      await onDeleted()
      onClose()
    } catch (failure) {
      setError((failure as Error).message)
      setBusy(false)
    }
  }

  return (
    <Modal
      opened
      onClose={onClose}
      title={`Konto „${account.name}“ löschen?`}
      closeButtonProps={{ 'aria-label': 'Schließen' }}
    >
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
                : `${counts.transfers} Umbuchungen werden zu Umsätzen ohne Kategorie auf dem jeweils anderen ` +
                  'Konto.'}{' '}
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

/** Whose IBANs an {@link IbanManager} shows. */
interface IbanManagerProps {
  account: Account
  /** Why the account could not be loaded again after a change. */
  loadError?: string
  /** Loads the accounts again. The dialog stays open. */
  onChanged: () => Promise<void>
}

/**
 * Shows the IBANs of an account, adds further ones and removes them after a confirmation.
 *
 * @param props - The account and what follows.
 * @returns The content of the dialog.
 */
function IbanManager({ account, loadError, onChanged }: IbanManagerProps) {
  const [iban, setIban] = useState('')
  const [error, setError] = useState<string>()
  const [busy, setBusy] = useState(false)
  // The IBAN that the user is asked about.
  const [removing, setRemoving] = useState<string>()
  const input = useRef<HTMLInputElement>(null)
  const removeButton = useRef<HTMLButtonElement>(null)
  const shownError = error ?? loadError

  /**
   * Makes a change and loads the accounts again. If the change failed, it also shows why.
   *
   * @param change - Sends the change to the backend. Rejects with a message for the user.
   */
  async function save(change: () => Promise<void>) {
    // The button loses the focus while it is disabled, or disappears.
    input.current?.focus()
    setBusy(true)
    setError(undefined)
    try {
      await change()
    } catch (failure) {
      setError((failure as Error).message)
    }
    // Also after a failure, which can mean that the list is outdated.
    await onChanged()
    setBusy(false)
    setRemoving(undefined)
  }

  /**
   * Adds the entered IBAN and empties the field for the next one.
   *
   * @param event - The form's submit event.
   */
  function add(event: FormEvent) {
    event.preventDefault()
    void save(async () => {
      await api(`/accounts/${account.id}/ibans`, 'POST', { iban })
      setIban('')
    })
  }

  /** Closes the confirmation and returns the focus to the button that opened it. */
  function cancelRemoval() {
    setRemoving(undefined)
    removeButton.current?.focus()
  }

  return (
    <Stack>
      <div aria-live="polite">
        {account.ibans.length === 0 ? (
          <Text c="dimmed">Ohne IBAN</Text>
        ) : (
          <List listStyleType="none" spacing={8}>
            {account.ibans.map((known) => (
              <List.Item key={known} styles={{ itemWrapper: { width: '100%' }, itemLabel: { width: '100%' } }}>
                <Group justify="space-between" gap={8}>
                  {formatIban(known)}
                  <Button
                    ref={known === removing ? removeButton : undefined}
                    variant="subtle"
                    color="red"
                    size="compact-sm"
                    aria-label={`IBAN ${formatIban(known)} entfernen`}
                    onClick={() => setRemoving(known)}
                    disabled={busy}
                  >
                    Entfernen
                  </Button>
                </Group>
              </List.Item>
            ))}
          </List>
        )}
      </div>
      {removing && (
        <Stack key={removing} role="group" aria-labelledby="iban-removal" className="panel" gap={12}>
          <Text id="iban-removal">
            IBAN {formatIban(removing)} entfernen? Unvollständige Umbuchungen mit dieser IBAN werden zu Umsätzen ohne
            Kategorie.
          </Text>
          <Group justify="flex-end">
            <Button variant="default" onClick={cancelRemoval} disabled={busy} autoFocus>
              Abbrechen
            </Button>
            <Button
              color="red"
              onClick={() => save(() => api(`/accounts/${account.id}/ibans/${removing}`, 'DELETE'))}
              loading={busy}
            >
              IBAN entfernen
            </Button>
          </Group>
        </Stack>
      )}
      <Flex component="form" onSubmit={add} wrap="wrap" gap={16} align="flex-end">
        <TextInput
          ref={input}
          flex="1 1 240px"
          label="Weitere IBAN"
          placeholder="DE00 0000 0000 0000 0000 00"
          value={iban}
          onChange={(event) => setIban(event.currentTarget.value)}
          aria-describedby="iban-hint"
          required
          data-autofocus
        />
        <Button type="submit" loading={busy}>
          Hinzufügen
        </Button>
        <Text id="iban-hint" size="xs" c="dimmed" w="100%">
          Vorhandene Umsätze mit dieser IBAN werden zu Umbuchungen und verlieren ihre Kategorie.
        </Text>
      </Flex>
      {shownError && <Alert color="red">{shownError}</Alert>}
    </Stack>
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
  const [today] = useState(() => new Date().toLocaleDateString('sv-SE'))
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
    } catch (failure) {
      setError((failure as Error).message)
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
            ? 'Ohne IBAN sind für das Konto keine Importe und keine automatischen Umbuchungen möglich. ' +
              'Eine IBAN lässt sich später hinzufügen.'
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
