import { Alert, Button, Container, Paper, PasswordInput, Stack, Text, TextInput, Title } from '@mantine/core'
import { useState, type FormEvent } from 'react'
import { api } from './api'

/** Logs the user in or, while no user exists, sets up the admin. */
export function LoginPage({ setup, onLogin }: { setup: boolean; onLogin: () => Promise<void> }) {
  const [name, setName] = useState('')
  const [password, setPassword] = useState('')
  const [error, setError] = useState<string>()
  const [busy, setBusy] = useState(false)

  async function submit(event: FormEvent) {
    event.preventDefault()
    setBusy(true)
    setError(undefined)
    try {
      await api(setup ? '/setup' : '/login', 'POST', { name, password })
      await onLogin()
    } catch (e) {
      setError((e as Error).message)
      setBusy(false)
    }
  }

  return (
    <Container component="main" size={420} my="xl">
      <Title order={1} ta="center" mb="lg">
        Finance Manager
      </Title>
      <Paper component="form" onSubmit={submit} withBorder p="lg">
        <Stack>
          <Title order={2} size="h3">
            {setup ? 'Einrichtung' : 'Anmeldung'}
          </Title>
          {setup && <Text>Lege deinen Namen und dein Passwort fest.</Text>}
          <TextInput
            label="Name"
            value={name}
            onChange={(event) => setName(event.currentTarget.value)}
            autoComplete="username"
            autoCapitalize="none"
            maxLength={100}
            required
            autoFocus
          />
          <PasswordInput
            label="Passwort"
            description={setup && 'Mindestens 8 Zeichen'}
            value={password}
            onChange={(event) => setPassword(event.currentTarget.value)}
            autoComplete={setup ? 'new-password' : 'current-password'}
            minLength={setup ? 8 : undefined}
            required
          />
          {error && <Alert color="red">{error}</Alert>}
          <Button type="submit" loading={busy}>
            {setup ? 'Einrichten' : 'Anmelden'}
          </Button>
        </Stack>
      </Paper>
    </Container>
  )
}
