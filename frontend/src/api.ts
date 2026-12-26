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
