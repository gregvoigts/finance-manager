import puppeteer from 'puppeteer-core'

/**
 * Starts the system's Firefox without a window.
 *
 * @param {'light' | 'dark'} scheme - The colour scheme the pages see.
 * @returns The browser, which the caller must close.
 */
export const launch = (scheme = 'light') =>
  puppeteer.launch({
    browser: 'firefox',
    executablePath: process.env.FIREFOX ?? '/usr/bin/firefox',
    headless: true,
    defaultViewport: { width: 1440, height: 900 },
    extraPrefsFirefox: { 'layout.css.prefers-color-scheme.content-override': scheme === 'dark' ? 0 : 1 },
  })

/**
 * Opens the app and logs in as its admin, who is created if the database is empty.
 *
 * @param page - A page of the browser.
 * @param {string} base - The address of the frontend, without a trailing slash.
 * @throws Error if the app accepts neither the setup nor the login.
 */
export async function login(page, base) {
  await page.goto(base)
  await page.evaluate(async () => {
    const body = JSON.stringify({ name: 'test', password: 'test-password-123' })
    const post = (path) =>
      fetch(`/api${path}`, { method: 'POST', headers: { 'content-type': 'application/json' }, body })
    if (!(await post('/setup')).ok) {
      const answer = await post('/login')
      if (!answer.ok) {
        throw new Error(await answer.text())
      }
    }
  })
}

/**
 * Imports an invented statement. The account is created if no account has the IBAN.
 *
 * @param page - A page that is logged in.
 * @param {string} accountName - The name for a new account.
 * @param {string} iban - The IBAN of the account. It must have valid check digits.
 * @param {{ date: string, counterparty: string, purpose: string, amount: string, pending?: boolean, iban?: string }[]}
 * rows - The movements. Dates look like 27.11.26 and must lie between 01.09.2026 and 01.12.2026, amounts like -12,00.
 * @throws Error with the app's answer if it refuses the statement.
 */
export async function importStatement(page, accountName, iban, rows) {
  const line = (...cells) => cells.map((cell) => `"${cell.replaceAll('"', '""')}"`).join(';')
  const csv = [
    line('Girokonto', iban),
    line('Zeitraum:', '01.09.2026 - 01.12.2026'),
    line('Kontostand vom 01.12.2026:', '100,00 €'),
    line(''),
    line(
      'Buchungsdatum', 'Wertstellung', 'Status', 'Zahlungspflichtige*r', 'Zahlungsempfänger*in', 'Verwendungszweck',
      'Umsatztyp', 'IBAN', 'Betrag (€)', 'Gläubiger-ID', 'Mandatsreferenz', 'Kundenreferenz',
    ),
    ...rows.map((row) => {
      const outgoing = row.amount.startsWith('-')
      return line(
        row.date, row.date, row.pending ? 'Vorgemerkt' : 'Gebucht',
        outgoing ? 'Erika Beispiel' : row.counterparty, outgoing ? row.counterparty : 'Erika Beispiel', row.purpose,
        outgoing ? 'Ausgang' : 'Eingang', row.iban ?? 'DE89370400440532013000', row.amount, '', '', '',
      )
    }),
    '',
  ].join('\n')
  await page.evaluate(async (accountName, csv) => {
    const form = new FormData()
    form.append('file', new Blob([csv]), 'umsaetze.csv')
    form.append('accountName', accountName)
    const answer = await fetch('/api/import', { method: 'POST', body: form })
    if (!answer.ok) {
      throw new Error(await answer.text())
    }
  }, accountName, csv)
}
