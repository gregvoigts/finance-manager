import { Alert, Text } from '@mantine/core'
import { formatDate, formatMoney, type BalanceGap } from './accounts'

/** Shows nothing if the account has no gaps. */
export function BalanceGapWarning({ accountName, gaps }: { accountName: string; gaps: BalanceGap[] }) {
  if (gaps.length === 0) {
    return null
  }

  return (
    <Alert color="orange" title={`${accountName}: Umsätze fehlen oder ein gemeldeter Kontostand stimmt nicht`}>
      {gaps.map((gap) => (
        <Text key={gap.from} size="sm">
          Zwischen den gemeldeten Kontoständen vom {formatDate(gap.from)} und {formatDate(gap.to)} fehlen{' '}
          {gap.difference > 0 ? 'Eingänge' : 'Ausgänge'} von {formatMoney(Math.abs(gap.difference))}.
        </Text>
      ))}
    </Alert>
  )
}
