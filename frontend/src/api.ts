import { useEffect, useState } from 'react'

/**
 * Calls the backend and returns its JSON answer. The body is sent as JSON, or as a form if it is FormData. Throws an Error whose message can be shown to the user.
 * If the session has expired, the page reloads and shows the login, then the same page again.
 */
export async function api<T = void>(path: string, method = 'GET', body?: unknown): Promise<T> {
  const json = body !== undefined && !(body instanceof FormData)
  let response: Response
  try {
    response = await fetch(`/api${path}`, {
      method,
      headers: json ? { 'Content-Type': 'application/json' } : undefined,
      body: json ? JSON.stringify(body) : (body as FormData | undefined),
    })
  } catch {
    throw new Error('Der Server ist nicht erreichbar.')
  }

  // At login, the same status means wrong credentials.
  if (response.status === 401 && path !== '/login') {
    window.location.reload()
    throw new Error('Deine Sitzung ist abgelaufen.')
  }

  if (!response.ok) {
    // The backend explains errors the user can fix in the "detail" of a problem response.
    const problem = await response.json().catch(() => null)
    throw new Error(problem?.detail ?? `Unerwarteter Fehler (${response.status}).`)
  }

  return response.status === 204 ? (undefined as T) : response.json()
}

/**
 * Loads data from the backend and loads it again whenever an argument changes. Until then, the previous answer stays.
 *
 * @typeParam T - The type of the answer.
 * @param path - The path below `/api`, or null to load nothing yet.
 * @param version - Change it to load the same path again.
 * @returns The newest answer, undefined before the first one, and the message if the last attempt failed.
 */
export function useApi<T>(path: string | null, version = 0) {
  const [data, setData] = useState<T>()
  const [error, setError] = useState<string>()

  useEffect(() => {
    if (path === null) {
      return
    }
    // A slow answer must not replace the one to a newer request.
    let outdated = false
    api<T>(path)
      .then((result) => {
        if (!outdated) {
          setData(result)
          setError(undefined)
        }
      })
      .catch((e: Error) => {
        if (!outdated) {
          setError(e.message)
        }
      })
    return () => {
      outdated = true
    }
  }, [path, version])

  return { data, error }
}
