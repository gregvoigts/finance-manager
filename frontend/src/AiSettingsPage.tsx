import { Alert, Button, Checkbox, Flex, Group, Input, Loader, NumberInput, Slider, Stack, Table, Text, TextInput, Title } from '@mantine/core'
import { useEffect, useState, type FormEvent } from 'react'
import { api } from './api'

/** The stored settings. The API key itself never leaves the backend. */
interface AiSettings {
  url: string
  model: string
  hasApiKey: boolean
  confidenceThreshold: number
  examplesPerTransaction: number
  transactionsPerRequest: number
  timeLimitMinutes: number
}

/** Shows the description of a field below its input. */
const hintBelow: ('label' | 'input' | 'description' | 'error')[] = ['label', 'input', 'description', 'error']

/** Private and loopback IPv4 addresses, in the form to which the URL parser normalizes them. */
const localIpv4 = /^(127\.\d+|10\.\d+|192\.168|172\.(1[6-9]|2\d|3[01]))\.\d+\.\d+$/
/** Loopback, unique local and link-local IPv6 addresses. */
const localIpv6 = /^\[(::1\]|f[cd]|fe[89ab])/
/** Names that public DNS does not resolve, or that a router answers itself. */
const localName = /^[^.:]+$|\.(localhost|local|lan|internal|home\.arpa|fritz\.box)$/

/**
 * Tells whether an address belongs to the home network, so that the data sent to it stays there.
 *
 * @param url - The address as entered.
 * @returns Undefined while the address is incomplete.
 */
function isLocal(url: string) {
  const host = URL.canParse(url) ? new URL(url).hostname : ''
  return host === '' ? undefined : localIpv4.test(host) || localIpv6.test(host) || localName.test(host)
}

/**
 * Configures and tests the LLM endpoint that categorizes transactions, and explains which data it receives.
 *
 * @returns The page.
 */
export function AiSettingsPage() {
  const [saved, setSaved] = useState<AiSettings>()
  const [url, setUrl] = useState('')
  const [model, setModel] = useState('')
  const [apiKey, setApiKey] = useState('')
  const [removeKey, setRemoveKey] = useState(false)
  const [threshold, setThreshold] = useState(0)
  // A text while the input is empty or not a number that JavaScript can represent. The backend explains what is wrong.
  const [examples, setExamples] = useState<number | string>('')
  const [requestSize, setRequestSize] = useState<number | string>('')
  const [timeLimit, setTimeLimit] = useState<number | string>('')
  const [showKey, setShowKey] = useState(false)
  const [busy, setBusy] = useState<'save' | 'test'>()
  const [result, setResult] = useState<{ ok: boolean; text: string }>()

  /**
   * Loads the stored settings into the form.
   *
   * @throws Error with a message for the user if that fails.
   */
  async function load() {
    const settings = await api<AiSettings>('/ai-settings')
    setSaved(settings)
    setUrl(settings.url)
    setModel(settings.model)
    setApiKey('')
    setRemoveKey(false)
    setThreshold(settings.confidenceThreshold)
    setExamples(settings.examplesPerTransaction)
    setRequestSize(settings.transactionsPerRequest)
    setTimeLimit(settings.timeLimitMinutes)
  }

  useEffect(() => {
    load().catch((e: Error) => setResult({ ok: false, text: e.message }))
  }, [])

  /**
   * Runs a request and shows its result.
   *
   * @param action - Which button to show as busy.
   * @param call - Sends the request.
   * @param success - The message to show if it succeeds.
   */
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

  /**
   * Saves the form.
   *
   * @param event - The form's submit event.
   */
  function save(event: FormEvent) {
    event.preventDefault()
    // For the backend, null keeps the stored key and an empty text removes it.
    const newKey = removeKey ? '' : apiKey || null
    void run(
      'save',
      async () => {
        await api('/ai-settings', 'PUT', {
          url,
          model,
          apiKey: newKey,
          confidenceThreshold: threshold,
          examplesPerTransaction: examples,
          transactionsPerRequest: requestSize,
          timeLimitMinutes: timeLimit,
        })
        await load()
      },
      'Einstellungen gespeichert',
    )
  }

  if (!saved) {
    return result ? <Alert color="red">{result.text}</Alert> : <Loader aria-label="Wird geladen" />
  }

  const changed =
    url !== saved.url ||
    model !== saved.model ||
    apiKey !== '' ||
    removeKey ||
    threshold !== saved.confidenceThreshold ||
    examples !== saved.examplesPerTransaction ||
    requestSize !== saved.transactionsPerRequest ||
    timeLimit !== saved.timeLimitMinutes
  const local = isLocal(url)

  return (
    <Stack gap={32}>
      <Title order={1}>KI-Einstellungen</Title>
      <Flex wrap="wrap" gap="40px 64px" align="flex-start">
        <Stack component="form" onSubmit={save} flex="1 1 380px" miw={0} maw={540} gap={24}>
          <TextInput
            label="Adresse"
            description="Zum Beispiel http://host.docker.internal:11434/v1 für Ollama auf demselben Rechner"
            inputWrapperOrder={hintBelow}
            type="url"
            value={url}
            onChange={(event) => setUrl(event.currentTarget.value)}
            required
          />
          <TextInput
            label="Modell"
            description="Genau wie im KI-Dienst angezeigt"
            inputWrapperOrder={hintBelow}
            value={model}
            onChange={(event) => setModel(event.currentTarget.value)}
            autoCapitalize="none"
            spellCheck={false}
            required
          />
          <Input.Wrapper
            id="api-key"
            label="API-Schlüssel (optional)"
            description={
              saved.hasApiKey
                ? 'Ein Schlüssel ist gespeichert. Leer lassen, um ihn zu behalten; bei einer neuen Adresse erneut eingeben.'
                : 'Kein Schlüssel gespeichert. Lokale Dienste brauchen meist keinen.'
            }
            inputWrapperOrder={hintBelow}
          >
            <Group gap={8} wrap="nowrap" align="flex-start">
              <Input
                id="api-key"
                flex={1}
                type={showKey ? 'text' : 'password'}
                value={apiKey}
                onChange={(event) => setApiKey(event.currentTarget.value)}
                // Keeps the browser from filling in the login password.
                autoComplete="new-password"
                disabled={removeKey}
              />
              <Button variant="default" onClick={() => setShowKey(!showKey)}>
                {showKey ? 'Verbergen' : 'Anzeigen'}
              </Button>
            </Group>
          </Input.Wrapper>
          {saved.hasApiKey && (
            <Checkbox
              label="Gespeicherten API-Schlüssel entfernen"
              checked={removeKey}
              onChange={(event) => setRemoveKey(event.currentTarget.checked)}
            />
          )}
          <div>
            <Group justify="space-between" align="baseline">
              <Text fw={600}>Schwelle für unsichere Zuordnungen</Text>
              <Text fz={19} fw={700}>
                {threshold} %
              </Text>
            </Group>
            <Slider
              mt={20}
              mb={14}
              step={5}
              label={null}
              thumbLabel="Schwelle für unsichere Zuordnungen in Prozent"
              value={threshold}
              onChange={setThreshold}
            />
            <Text size="xs" c="dimmed">
              Ist sich die KI zu weniger als {threshold} % sicher, landet der Umsatz bei den unsicheren.
            </Text>
          </div>
          <NumberInput
            label="Beispiele pro Umsatz"
            description="So viele deiner eigenen Zuordnungen zeigt die App der KI höchstens als Vorbild. Mit 0 sendet sie keine."
            inputWrapperOrder={hintBelow}
            // Only for the arrows: the backend refuses other values with an explanation instead of changing them here.
            min={0}
            clampBehavior="none"
            value={examples}
            onChange={setExamples}
            required
          />
          <NumberInput
            label="Umsätze pro Anfrage"
            description="So viele Umsätze ordnet die KI höchstens auf einmal zu. Manche Modelle brauchen weniger."
            inputWrapperOrder={hintBelow}
            min={1}
            clampBehavior="none"
            value={requestSize}
            onChange={setRequestSize}
            required
          />
          <NumberInput
            label="Zeitlimit in Minuten"
            description="So lange wartet die App auf eine Antwort. Ein lokaler Dienst muss das Modell eventuell erst laden."
            inputWrapperOrder={hintBelow}
            min={1}
            clampBehavior="none"
            value={timeLimit}
            onChange={setTimeLimit}
            required
          />
          {result && !result.ok && <Alert color="red">{result.text}</Alert>}
          <Group>
            <Button type="submit" loading={busy === 'save'} disabled={busy === 'test'}>
              Einstellungen speichern
            </Button>
            <Button
              variant="default"
              onClick={() => run('test', () => api('/ai-settings/test', 'POST'), 'Die Verbindung funktioniert')}
              loading={busy === 'test'}
              disabled={changed || saved.url === '' || busy === 'save'}
            >
              Verbindung testen
            </Button>
            <Text fw={600} role="status">
              {result?.ok && result.text}
            </Text>
          </Group>
          {(changed || saved.url === '') && (
            <Text size="xs" c="dimmed">
              Getestet werden die gespeicherten Einstellungen. Speichere sie zuerst.
            </Text>
          )}
        </Stack>
        <Stack component="aside" aria-label="Datenschutz" flex="1 1 320px" miw={0} maw={460} gap={24}>
          {local === true && (
            <Alert color="green" title="Deine Daten bleiben im Heimnetz">
              Die eingetragene Adresse ist lokal.
            </Alert>
          )}
          {local === false && (
            <Alert color="orange" title="Deine Umsatzdaten verlassen das Heimnetz">
              Diese Adresse ist nicht lokal. Mit einem lokalen Modell, etwa in LM Studio oder Ollama, bleiben die Daten
              bei dir.
            </Alert>
          )}
          <Stack gap={12}>
            <Title order={2}>Das sendet die App nach jedem Import</Title>
            <Table>
              <Table.Tbody>
                {[
                  { name: 'Umsätze ohne Kategorie', content: 'Gegenüber, Verwendungszweck und Betrag' },
                  { name: 'Deine Kategorien', content: 'Alle Namen' },
                  { name: 'Deine Zuordnungen', content: 'Als Beispiele, nur Gegenüber und Kategorie' },
                ].map(({ name, content }) => (
                  <Table.Tr key={name}>
                    <Table.Th scope="row" w="44%" fw={600} style={{ verticalAlign: 'top' }}>
                      {name}
                    </Table.Th>
                    <Table.Td>{content}</Table.Td>
                  </Table.Tr>
                ))}
              </Table.Tbody>
            </Table>
          </Stack>
        </Stack>
      </Flex>
    </Stack>
  )
}
