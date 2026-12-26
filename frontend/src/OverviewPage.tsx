import { Alert, Anchor, Loader, Stack, Table, Text, Title } from '@mantine/core'
import { Link } from 'react-router'
import { formatDate, formatMoney, useOverview } from './accounts'
import { BalanceGapWarning } from './BalanceGapWarning'

export function OverviewPage() {
  const { overview, error } = useOverview()

  return (
    <Stack>
      <Title order={2}>Übersicht</Title>
      {error && <Alert color="red">{error}</Alert>}
      {!overview && !error && <Loader aria-label="Wird geladen" />}
      {overview?.accounts.length === 0 && (
        <Text>
          Du hast noch keine Konten.{' '}
          <Anchor component={Link} to="/konten">
            Konto anlegen
          </Anchor>
        </Text>
      )}
      {overview?.accounts.map((account) => (
        <BalanceGapWarning key={account.id} accountName={account.name} gaps={account.balanceGaps} />
      ))}
      {overview && overview.accounts.length > 0 && (
        <Table.ScrollContainer minWidth={480}>
          <Table>
            <Table.Thead>
              <Table.Tr>
                <Table.Th>Konto</Table.Th>
                <Table.Th>Stand vom</Table.Th>
                <Table.Th ta="right">Kontostand</Table.Th>
                <Table.Th ta="right">Kontostand inkl. Vormerkungen</Table.Th>
              </Table.Tr>
            </Table.Thead>
            <Table.Tbody>
              {overview.accounts.map((account) => (
                <Table.Tr key={account.id}>
                  <Table.Td>{account.name}</Table.Td>
                  <Table.Td>{formatDate(account.balanceDate)}</Table.Td>
                  <Table.Td ta="right">{formatMoney(account.balance)}</Table.Td>
                  <Table.Td ta="right">{formatMoney(account.projectedBalance)}</Table.Td>
                </Table.Tr>
              ))}
            </Table.Tbody>
            <Table.Tfoot>
              <Table.Tr>
                <Table.Th colSpan={2}>Gesamt</Table.Th>
                <Table.Th ta="right">{formatMoney(overview.total)}</Table.Th>
                <Table.Th ta="right">{formatMoney(overview.projectedTotal)}</Table.Th>
              </Table.Tr>
            </Table.Tfoot>
          </Table>
        </Table.ScrollContainer>
      )}
    </Stack>
  )
}
