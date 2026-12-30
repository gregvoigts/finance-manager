import { useCallback, useEffect, useState } from 'react'
import { api } from './api'

/** Two consecutive reported balances that do not match the booked movements between them. */
export interface BalanceGap {
  from: string
  to: string
  /** Positive if incoming money is missing, negative if outgoing money is. */
  difference: number
}

/** An account in the overview. */
export interface Account {
  id: number
  name: string
  /** In the order they were added. Empty for an account without any. */
  ibans: string[]
  /** The booked balance on balanceDate, calculated from the newest reported one. */
  balance: number
  balanceDate: string
  /** The booked balance plus all pending movements. */
  projectedBalance: number
  reportedBalance: number
  reportedDate: string
  balanceGaps: BalanceGap[]
}

interface Overview {
  accounts: Account[]
  total: number
  projectedTotal: number
}

export function useOverview() {
  const [overview, setOverview] = useState<Overview>()
  const [error, setError] = useState<string>()

  const reload = useCallback(async () => {
    try {
      setOverview(await api<Overview>('/accounts'))
      setError(undefined)
    } catch (e) {
      setError((e as Error).message)
    }
  }, [])

  useEffect(() => {
    void reload()
  }, [reload])

  return { overview, error, reload }
}

const euro = new Intl.NumberFormat('de-DE', { style: 'currency', currency: 'EUR' })

/**
 * Formats an amount for display.
 *
 * @param amount - The amount in euros.
 * @returns The amount with two decimals, the currency and, if negative, a typographic minus sign.
 */
export const formatMoney = (amount: number) => euro.format(amount).replace('-', '−')

/**
 * Formats the amount of a movement, whose direction matters even if it is positive.
 *
 * @param amount - The amount in euros, negative when money leaves the account.
 * @returns The amount as in {@link formatMoney}, with a plus sign if it is positive.
 */
export const formatSignedMoney = (amount: number) => (amount > 0 ? '+' : '') + formatMoney(amount)

/** Formats an ISO date without a time, such as 2026-12-26. */
export const formatDate = (date: string) =>
  new Date(date).toLocaleDateString('de-DE', { day: '2-digit', month: '2-digit', year: 'numeric', timeZone: 'UTC' })

export const formatIban = (iban: string) => iban.replace(/(.{4})(?=.)/g, '$1 ')
