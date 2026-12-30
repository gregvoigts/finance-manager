import { Alert, Box, Button, Flex, Group, List, Stack, Table, Text, TextInput, Title } from '@mantine/core'
import { useState, type FormEvent } from 'react'
import { Link } from 'react-router'
import { formatDate, formatIban, formatMoney, type BalanceGap } from './accounts'
import { api } from './api'
import { BalanceGapWarning } from './BalanceGapWarning'

/** What an import has changed. */
interface Summary {
  accountName: string
  new: number
  alreadyKnown: number
  newlyBooked: number
  skippedPending: number
  transfers: number
  droppedPending: { bookingDate: string; counterparty: string; purpose: string; amount: number }[]
  balanceGaps: BalanceGap[]
}

// The backend checks the same limit, but may close the connection before a much larger upload can read its answer.
const maxMegabytes = 5

/**
 * Imports a statement. If its account is unknown, asks for a name and creates it.
 *
 * @returns The page with the form and, after an import, its result.
 */
export function ImportPage() {
  const [file, setFile] = useState<File | null>(null)
  const [unknownIban, setUnknownIban] = useState<string>()
  const [accountName, setAccountName] = useState('')
  const [summary, setSummary] = useState<Summary>()
  const [error, setError] = useState<string>()
  const [busy, setBusy] = useState(false)

  /**
   * Starts over with another file.
   *
   * @param selected - The chosen file, or null for none.
   */
  function selectFile(selected: File | null) {
    setFile(selected)
    setUnknownIban(undefined)
    setAccountName('')
    setSummary(undefined)
    setError(undefined)
  }

  /**
   * Imports the chosen file, or shows why that is not possible.
   *
   * @param event - The form's submit event.
   */
  async function submit(event: FormEvent) {
    event.preventDefault()
    if (!file) {
      setError('Bitte wähle eine Umsatzliste aus.')
      return
    }
    if (file.size > maxMegabytes * 1024 * 1024) {
      setError(`Die Datei ist größer als ${maxMegabytes} MB.`)
      return
    }

    const form = new FormData()
    form.append('file', file)
    if (unknownIban) {
      form.append('accountName', accountName)
    }
    setBusy(true)
    setError(undefined)
    setSummary(undefined)
    try {
      const result = await api<Summary | { unknownIban: string }>('/import', 'POST', form)
      if ('unknownIban' in result) {
        setUnknownIban(result.unknownIban)
      } else {
        selectFile(null)
        setSummary(result)
      }
    } catch (e) {
      setError((e as Error).message)
    } finally {
      setBusy(false)
    }
  }

  return (
    <Stack gap={32}>
      <Title order={1}>Import</Title>
      <Flex wrap="wrap" gap="40px 56px" align="flex-start">
        <Stack component="form" onSubmit={submit} flex="1 1 380px" miw={0} gap={16}>
          <div>
            <Title order={2}>Umsatzliste</Title>
            <Text c="dimmed">CSV-Export deiner Bank für ein Konto</Text>
          </div>
          <label className="dropZone">
            <svg
              width="36"
              height="36"
              viewBox="0 0 36 36"
              fill="none"
              stroke="var(--mantine-color-anchor)"
              strokeWidth="2.2"
              strokeLinecap="round"
              strokeLinejoin="round"
              aria-hidden="true"
            >
              <path d="M18 5v18M11 16.5l7 7 7-7M6 24v5a2 2 0 0 0 2 2h20a2 2 0 0 0 2-2v-5" />
            </svg>
            <Text component="span" fz={17} fw={650} style={{ overflowWrap: 'anywhere' }}>
              {file?.name ?? 'CSV-Datei auswählen'}
            </Text>
            <Text component="span" c="dimmed">
              {file ? 'Bereit zum Importieren' : 'oder hierher ziehen'}
            </Text>
            <input
              type="file"
              accept=".csv,text/csv"
              disabled={busy}
              onChange={(event) => {
                selectFile(event.currentTarget.files?.[0] ?? null)
                // Otherwise choosing the same file again would not be a change.
                event.currentTarget.value = ''
              }}
            />
          </label>
          {unknownIban && (
            <>
              <Alert>
                Das Konto {formatIban(unknownIban)} gibt es noch nicht. Gib ihm einen Namen, um es anzulegen und die
                Umsatzliste zu importieren.
              </Alert>
              <TextInput
                label="Name des Kontos"
                value={accountName}
                onChange={(event) => setAccountName(event.currentTarget.value)}
                maxLength={100}
                required
                autoFocus
              />
            </>
          )}
          {error && <Alert color="red">{error}</Alert>}
          <Button type="submit" loading={busy}>
            {unknownIban ? 'Konto anlegen und importieren' : 'Importieren'}
          </Button>
        </Stack>
        <Box flex="1 1 380px" miw={0} role="status">
          {summary && <ImportResult summary={summary} />}
        </Box>
      </Flex>
    </Stack>
  )
}

/**
 * Shows what an import has changed.
 *
 * @param props - The backend's summary of the import.
 * @returns The numbers, the dropped pending movements and a warning if balances do not match.
 */
function ImportResult({ summary }: { summary: Summary }) {
  return (
    <Stack gap={16}>
      <div>
        <Title order={2}>Import abgeschlossen</Title>
        <Text c="dimmed">{summary.accountName}</Text>
      </div>
      <Group
        justify="space-between"
        p={24}
        bg="var(--mantine-color-green-light)"
        c="var(--mantine-color-green-light-color)"
        style={{ borderRadius: 14 }}
      >
        <Group gap={12} align="baseline">
          <Text component="span" fz={48} fw={750} lh={1} lts="-0.03em">
            {summary.new}
          </Text>
          <Text component="span" fz={17} fw={650}>
            {summary.new === 1 ? 'neuer Umsatz' : 'neue Umsätze'}
          </Text>
        </Group>
        <Button component={Link} to="/umsaetze" variant="outline" color="var(--mantine-color-green-light-color)">
          Umsätze ansehen
        </Button>
      </Group>
      <Table>
        <Table.Tbody>
          {[
            { label: 'Bereits bekannt', count: summary.alreadyKnown },
            { label: 'Neu gebucht', count: summary.newlyBooked },
            { label: 'Umbuchungen', count: summary.transfers },
            { label: 'Entfallene Vormerkungen', count: summary.droppedPending.length },
            { label: 'Übersprungene Vormerkungen', count: summary.skippedPending },
          ].map(({ label, count }) => (
            <Table.Tr key={label} c={count === 0 ? 'dimmed' : undefined}>
              <Table.Th scope="row">{label}</Table.Th>
              <Table.Td className="amount" fw={count === 0 ? undefined : 650}>
                {count}
              </Table.Td>
            </Table.Tr>
          ))}
        </Table.Tbody>
      </Table>
      {summary.droppedPending.length > 0 && (
        <div>
          <Text fw={600}>Entfallene Vormerkungen</Text>
          <List>
            {summary.droppedPending.map((movement, index) => (
              // The movements have no id, and the list never changes.
              // oxlint-disable-next-line react/no-array-index-key
              <List.Item key={index}>
                {formatDate(movement.bookingDate)}, {movement.counterparty}, {movement.purpose}:{' '}
                {formatMoney(movement.amount)}
              </List.Item>
            ))}
          </List>
        </div>
      )}
      <BalanceGapWarning accountName={summary.accountName} gaps={summary.balanceGaps} />
    </Stack>
  )
}
