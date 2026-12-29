import { Alert, Button, Group, Loader, Stack, Text } from '@mantine/core'
import { useCallback, useEffect, useState } from 'react'
import { api } from './api'

/** The state of the AI categorization. */
interface Status {
  active: boolean
  /** Why the last run failed, null after a successful one. */
  error: string | null
  /** What to change after unreadable answers in the last run, null without any. */
  hint: string | null
}

/**
 * Starts the AI categorization and shows whether it is running why it last failed, and what to change after
 * unreadable answers.
 *
 * @param props - What to do when a run has finished.
 * @returns The button with the current state.
 */
export function AiCategorization({ onFinished }: { onFinished: () => void }) {
  const [status, setStatus] = useState<Status>()
  const [error, setError] = useState<string>()
  const active = status?.active ?? false

  /**
   * Loads the state. A failure is shown instead of thrown.
   *
   * @returns The state, or undefined after a failure.
   */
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

  /** Starts a run, or shows why that failed. */
  async function start() {
    try {
      await api('/ai-categorization', 'POST')
      setStatus({ active: true, error: null, hint: null })
    } catch (e) {
      setError((e as Error).message)
    }
  }

  const errorText = error ?? (active ? null : status?.error)

  return (
    <Stack gap="xs">
      <Group justify="flex-end" gap={0}>
        <Group gap="xs" mr={active ? 'md' : 0} role="status">
          {active && (
            <>
              <Loader size="xs" aria-hidden />
              <Text>KI-Zuordnung läuft …</Text>
            </>
          )}
        </Group>
        <Button onClick={start} disabled={active}>
          Umsätze ohne Kategorie per KI zuordnen
        </Button>
      </Group>
      {errorText && (
        <Alert color="red" title="KI-Zuordnung fehlgeschlagen">
          {errorText}
        </Alert>
      )}
      {!active && status?.hint && (
        <Alert color="orange" title="Antworten der KI waren nicht lesbar">
          Deshalb fehlen vielleicht Zuordnungen. {status.hint}
        </Alert>
      )}
    </Stack>
  )
}
