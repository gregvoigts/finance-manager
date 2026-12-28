/** An entry of the transaction list: a transaction, or a transfer seen from one of its accounts. */
export interface Transaction {
  id: number
  accountName: string
  /** The other account of a transfer, null for a transaction. */
  transferAccountName: string | null
  /** A transfer that only one of its accounts' statements has shown so far. */
  halfKnown: boolean
  bookingDate: string
  counterparty: string
  purpose: string
  amount: number
  pending: boolean
  /** Always null for a transfer. */
  categoryId: number | null
  /** In percent. Null unless the AI set the category. */
  confidence: number | null
  /** The confidence is below the user's threshold. */
  uncertain: boolean
}

/** The backend's answer to a search for transactions, newest first. */
export interface TransactionList {
  transactions: Transaction[]
  /** The number of all matches, of which the list may hold only the first. */
  total: number
}
