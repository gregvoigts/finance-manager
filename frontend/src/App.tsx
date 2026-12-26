import { Alert, Center, Loader } from '@mantine/core'
import { useEffect, useState } from 'react'
import { BrowserRouter } from 'react-router'
import { api } from './api'
import { Layout } from './Layout'
import { LoginPage } from './LoginPage'

interface Session {
  setupRequired: boolean
  userName: string | null
}

export function App() {
  const [session, setSession] = useState<Session>()
  const [error, setError] = useState<string>()

  const loadSession = async () => setSession(await api<Session>('/session'))

  useEffect(() => {
    loadSession().catch((e: Error) => setError(e.message))
  }, [])

  if (error) {
    return <Alert color="red">{error}</Alert>
  }

  if (!session) {
    return (
      <Center h="100vh">
        <Loader aria-label="Wird geladen" />
      </Center>
    )
  }

  if (session.userName === null) {
    return <LoginPage setup={session.setupRequired} onLogin={loadSession} />
  }

  return (
    <BrowserRouter>
      <Layout userName={session.userName} />
    </BrowserRouter>
  )
}
