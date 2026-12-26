import { Alert, Button, Checkbox, Group, Loader, NumberInput, PasswordInput, Stack, TextInput, Title } from '@mantine/core'
import { useEffect, useState, type FormEvent } from 'react'
import { api } from './api'

interface AiSettings {
  url: string
  model: string
  hasApiKey: boolean
  confidenceThreshold: number
}

/** Configures and tests the LLM endpoint that categorizes transactions. */
export function AiSettingsPage() {
  const [saved, setSaved] = useState<AiSettings>()
  const [url, setUrl] = useState('')
  const [model, setModel] = useState('')
  const [apiKey, setApiKey] = useState('')
  const [removeKey, setRemoveKey] = useState(false)
  const [threshold, setThreshold] = useState<number | string>('')
  const [busy, setBusy] = useState<'save' | 'test'>()
  const [result, setResult] = useState<{ ok: boolean; text: string }>()

  async function load() {
    const settings = await api<AiSettings>('/ai-settings')
    setSaved(settings)
    setUrl(settings.url)
    setModel(settings.model)
    setApiKey('')
    setRemoveKey(false)
    setThreshold(settings.confidenceThreshold)
  }

  useEffect(() => {
    load().catch((e: Error) => setResult({ ok: false, text: e.message }))
  }, [])

  async function run(action: 'save' | 'test', call: () => Promise<void>, success: string) {
    setBusy(action)
    setResult(undefined)
    try {
      await call()
      setResult({ ok: true, text: success })
    } catch (e) {
      setResult({ ok: false, text: (e as Error).message })
    }
    setBusy(undefined)
  }

  function save(event: FormEvent) {
    event.preventDefault()
    // For the backend, null keeps the stored key and an empty text removes it.
    const newKey = removeKey ? '' : apiKey || null
    void run(
      'save',
      async () => {
        await api('/ai-settings', 'PUT', { url, model, apiKey: newKey, confidenceThreshold: threshold })
        await load()
      },
      'Die Einstellungen sind gespeichert.',
    )
  }

  const message = result && (
    <Alert color={result.ok ? 'green' : 'red'} role={result.ok ? 'status' : 'alert'}>
      {result.text}
    </Alert>
  )

  if (!saved) {
    return message ?? <Loader aria-label="Wird geladen" />
  }

  const changed =
    url !== saved.url ||
    model !== saved.model ||
    apiKey !== '' ||
    removeKey ||
    threshold !== saved.confidenceThreshold

  return (
    <Stack component="form" onSubmit={save} maw={560}>
      <Title order={2}>KI-Einstellungen</Title>
      <Alert color="yellow" title="Cloud-Dienste erhalten deine Umsatzdaten">
        Nach jedem Import sendet die App Gegenüber, Verwendungszweck und Betrag der Umsätze ohne Kategorie an die
        eingetragene Adresse, dazu deine Kategorien und Beispiele deiner eigenen Zuordnungen. Die Beispiele enthalten
        nur Gegenüber und Kategorie.
        Gehört sie zu einem Cloud-Dienst, verlassen diese Daten dein Heimnetz. Mit einem lokalen Modell, etwa in
        LM Studio oder Ollama, bleiben sie dort.
      </Alert>
      <TextInput
        label="Adresse"
        description="Zum Beispiel http://host.docker.internal:11434/v1 für Ollama auf demselben Rechner"
        type="url"
        value={url}
        onChange={(event) => setUrl(event.currentTarget.value)}
        required
      />
      <TextInput
        label="Modell"
        description="Genau wie im KI-Dienst angezeigt"
        value={model}
        onChange={(event) => setModel(event.currentTarget.value)}
        autoCapitalize="none"
        spellCheck={false}
        required
      />
      <PasswordInput
        label="API-Schlüssel (optional)"
        description={
          saved.hasApiKey
            ? 'Ein Schlüssel ist gespeichert. Leer lassen, um ihn zu behalten; bei einer neuen Adresse erneut eingeben.'
            : 'Kein Schlüssel gespeichert. Lokale Dienste brauchen meist keinen.'
        }
        value={apiKey}
        onChange={(event) => setApiKey(event.currentTarget.value)}
        // Keeps the browser from filling in the login password.
        autoComplete="new-password"
        disabled={removeKey}
      />
      {saved.hasApiKey && (
        <Checkbox
          label="Gespeicherten API-Schlüssel entfernen"
          checked={removeKey}
          onChange={(event) => setRemoveKey(event.currentTarget.checked)}
        />
      )}
      <NumberInput
        label="Schwelle für unsichere Zuordnungen"
        description="Zuordnungen mit geringerer Konfidenz werden als unsicher markiert"
        value={threshold}
        onChange={setThreshold}
        min={0}
        max={100}
        allowDecimal={false}
        suffix=" %"
        required
      />
      {message}
      <Group>
        <Button type="submit" loading={busy === 'save'} disabled={busy === 'test'}>
          Speichern
        </Button>
        <Button
          variant="default"
          onClick={() => run('test', () => api('/ai-settings/test', 'POST'), 'Die Verbindung funktioniert.')}
          loading={busy === 'test'}
          disabled={changed || saved.url === '' || busy === 'save'}
        >
          Verbindung testen
        </Button>
      </Group>
      {(changed || saved.url === '') && 'Getestet werden die gespeicherten Einstellungen. Speichere sie zuerst.'}
    </Stack>
  )
}
