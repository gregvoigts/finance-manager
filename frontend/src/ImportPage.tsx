import { Alert, Anchor, Box, Button, FileInput, List, Stack, Text, TextInput, Title } from '@mantine/core'
import { useState, type FormEvent } from 'react'
import { Link } from 'react-router'
import { formatDate, formatIban, formatMoney, type BalanceGap } from './accounts'
import { api } from './api'
import { BalanceGapWarning } from './BalanceGapWarning'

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

export function ImportPage() {
  const [file, setFile] = useState<File | null>(null)
  const [unknownIban, setUnknownIban] = useState<string>()
  const [accountName, setAccountName] = useState('')
  const [summary, setSummary] = useState<Summary>()
  const [error, setError] = useState<string>()
  const [busy, setBusy] = useState(false)

  function selectFile(selected: File | null) {
    setFile(selected)
    setUnknownIban(undefined)
    setAccountName('')
    setSummary(undefined)
    setError(undefined)
  }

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
    <Stack>
      <Title order={2}>Import</Title>
      <Stack component="form" onSubmit={submit} maw={480}>
        <FileInput
          label="Umsatzliste"
          description="CSV-Export deiner Bank für ein Konto"
          placeholder="Datei auswählen"
          accept=".csv,text/csv"
          value={file}
          onChange={selectFile}
          disabled={busy}
          clearable
          clearButtonProps={{ 'aria-label': 'Auswahl entfernen' }}
        />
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
      {summary && (
        <Alert color="green" title={`Import für ${summary.accountName} abgeschlossen`} role="status" maw={480}>
          <Text size="sm">Neue Umsätze: {summary.new}</Text>
          <Text size="sm">Umbuchungen: {summary.transfers}</Text>
          <Text size="sm">Bereits bekannt: {summary.alreadyKnown}</Text>
          <Text size="sm">Neu gebucht: {summary.newlyBooked}</Text>
          <Text size="sm">Übersprungene Vormerkungen: {summary.skippedPending}</Text>
          <Text size="sm">Entfallene Vormerkungen: {summary.droppedPending.length}</Text>
          {summary.droppedPending.length > 0 && (
            <List size="sm">
              {summary.droppedPending.map((movement, index) => (
                <List.Item key={index}>
                  {formatDate(movement.bookingDate)}, {movement.counterparty}, {movement.purpose}:{' '}
                  {formatMoney(movement.amount)}
                </List.Item>
              ))}
            </List>
          )}
          <Anchor component={Link} to="/umsaetze" size="sm">
            Umsätze ansehen
          </Anchor>
        </Alert>
      )}
      {summary && (
        <Box maw={480}>
          <BalanceGapWarning accountName={summary.accountName} gaps={summary.balanceGaps} />
        </Box>
      )}
    </Stack>
  )
}
