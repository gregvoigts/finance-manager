/** An entry of the transaction list: a transaction, or a transfer seen from one of its accounts. */
export interface Transaction {
  id: number
  accountName: string
  /** The other account of a transfer, null for a transaction. */
  transferAccountName: string | null
  /** The account a transfer's money leaves, null for a transaction. */
  senderName: string | null
  /** The account a transfer's money reaches, null for a transaction. */
  recipientName: string | null
  /** A transfer that only one of its accounts' statements has shown so far. */
  halfKnown: boolean
  bookingDate: string
  counterparty: string
  purpose: string
  /** In euros, negative when money leaves the account from which the entry is seen. */
  amount: number
  /** Whether to show the amount with its sign. False for a transfer unless exactly one of its accounts is filtered. */
  amountHasSign: boolean
  pending: boolean
  /** Always null for a transfer. */
  categoryId: number | null
  /** In percent. Null unless the AI set the category. */
  confidence: number | null
  /** The confidence is below the user's threshold. */
  uncertain: boolean
}

/** The backend's answer to a search for transactions, in the requested order. */
export interface TransactionList {
  transactions: Transaction[]
  /** The number of all matches, of which the list may hold only the first. */
  total: number
}

/** Everything known about a transaction or transfer. */
export interface EntryDetails {
  id: number
  /** Always null for a transfer. */
  categoryId: number | null
  /** Null without a category. */
  categorizedBy: 'User' | 'Ai' | null
  /** In percent. Null unless the AI set the category. */
  confidence: number | null
  /** The confidence is below the user's threshold. */
  uncertain: boolean
  /** One side for a transaction. Two for a transfer, the sender first. */
  sides: EntrySide[]
}

/** A transaction or transfer as one account sees it. */
export interface EntrySide {
  accountId: number
  accountName: string
  /** In the order they were added. Empty for an account without any. */
  accountIbans: string[]
  bookingDate: string
  valueDate: string
  pending: boolean
  /** Negative when money leaves the account. */
  amount: number
  counterparty: string
  /** Empty if the bank named none. */
  counterpartyIban: string
  purpose: string
  /** The columns of the statement row. Null while no statement of the account has shown this side. */
  original: string[] | null
}

/**
 * Saves the user's choice of a category for some transactions. Never rejects.
 *
 * @param ids - The transactions.
 * @param categoryId - The category, or null for none.
 * @returns Whether all of them were saved.
 */
export type AssignCategory = (ids: number[], categoryId: number | null) => Promise<boolean>
