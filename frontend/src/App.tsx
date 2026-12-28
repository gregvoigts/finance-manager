import { Alert, Center, Loader } from '@mantine/core'
import { useEffect, useState } from 'react'
import { BrowserRouter } from 'react-router'
import { api } from './api'
import { Layout } from './Layout'
import { LoginPage } from './LoginPage'

/** Who is logged in. */
interface Session {
  /** There is no user yet, so the first one has to be created. */
  setupRequired: boolean
  /** Null if nobody is logged in. */
  userName: string | null
}

/**
 * The whole app: the login, or the pages once the user is logged in.
 *
 * @returns The app, or a loading indicator until the session is known.
 */
export function App() {
  const [session, setSession] = useState<Session>()
  const [error, setError] = useState<string>()

  /** Asks the backend again who is logged in. Rejects with a message for the user if that fails. */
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
    // Inputs whose value is in the address, such as the search, would lose keystrokes if transitions delayed it.
    <BrowserRouter useTransitions={false}>
      <Layout userName={session.userName} />
    </BrowserRouter>
  )
}
