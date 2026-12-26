import { Alert, Button, Group, Loader, Stack, Text } from '@mantine/core'
import { useCallback, useEffect, useState } from 'react'
import { api } from './api'

interface Status {
  active: boolean
  /** Why the last run failed, null after a successful one. */
  error: string | null
}

/** Starts the AI categorization and shows whether it is running and why it last failed. */
export function AiCategorization({ onFinished }: { onFinished: () => void }) {
  const [status, setStatus] = useState<Status>()
  const [error, setError] = useState<string>()
  const active = status?.active ?? false

  const load = useCallback(async () => {
    try {
      const current = await api<Status>('/ai-categorization')
      setStatus(current)
      setError(undefined)
      return current
    } catch (e) {
      setError((e as Error).message)
    }
  }, [])

  useEffect(() => {
    void load()
  }, [load])

  useEffect(() => {
    if (!active) {
      return
    }
    const timer = setInterval(async () => {
      if ((await load())?.active === false) {
        onFinished()
      }
    }, 2000)
    return () => clearInterval(timer)
  }, [active, load, onFinished])

  async function start() {
    try {
      await api('/ai-categorization', 'POST')
      setStatus({ active: true, error: null })
    } catch (e) {
      setError((e as Error).message)
    }
  }

  const errorText = error ?? (active ? null : status?.error)

  return (
    <Stack gap="xs">
      <Group>
        <Button variant="default" onClick={start} disabled={active}>
          Umsätze ohne Kategorie per KI zuordnen
        </Button>
        <Group gap="xs" role="status">
          {active && (
            <>
              <Loader size="xs" aria-hidden />
              <Text size="sm">KI-Zuordnung läuft …</Text>
            </>
          )}
        </Group>
      </Group>
      {errorText && (
        <Alert color="red" title="KI-Zuordnung fehlgeschlagen">
          {errorText}
        </Alert>
      )}
    </Stack>
  )
}
