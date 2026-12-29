import { Alert, Anchor, Badge, Box, Button, Flex, Group, Loader, SimpleGrid, Stack, Table, Text, Title } from '@mantine/core'
import { IconDots, IconQuestionMark } from '@tabler/icons-react'
import { useState, type ReactNode } from 'react'
import { Link } from 'react-router'
import { formatDate, formatMoney, formatSignedMoney, useOverview } from './accounts'
import { useApi } from './api'
import { BalanceGapWarning } from './BalanceGapWarning'
import { useCategories } from './categories'
import { CategoryIcon } from './categoryIcons'
import { hasFigures, monthNames, type Report } from './report'
import type { Transaction, TransactionList } from './transactions'

/** How many entries each short list shows. */
const previewSize = 3
/** How many categories the month shows by name before it sums up the others. */
const namedCategories = 6

/**
 * The start page: the newest month, the balances, the categorizations to check and the newest transactions. A section
 * without data is left out.
 *
 * @returns The page.
 */
export function OverviewPage() {
  const { overview, error: accountsError } = useOverview()
  const { categories, error: categoriesError } = useCategories()
  const { data: report, error: reportError } = useApi<Report>('/monthly-report')
  const { data: uncertain, error: uncertainError } = useApi<TransactionList>(
    `/transactions?uncertain=true&limit=${previewSize}`,
  )
  const { data: uncategorized, error: uncategorizedError } = useApi<TransactionList>(
    `/transactions?uncategorized=true&limit=${previewSize}`,
  )
  const { data: newest, error: newestError } = useApi<TransactionList>(`/transactions?limit=${previewSize}`)

  const error =
    accountsError ?? categoriesError ?? reportError ?? uncertainError ?? uncategorizedError ?? newestError
  const toCheck = (uncertain?.total ?? 0) + (uncategorized?.total ?? 0)
  const month = report ? monthNames('long').findLastIndex((_, index) => hasFigures(report, index)) : -1

  /**
   * Shows the category of an entry.
   *
   * @param entry - The transaction or transfer.
   * @param suffix - Follows the category's name.
   * @returns The category's icon and name, or what the entry is instead.
   */
  const renderCategory = (entry: Transaction, suffix = '') => {
    if (entry.transferAccountName !== null) {
      return 'Umbuchung'
    }
    const category = categories?.find((other) => other.id === entry.categoryId)
    if (!category) {
      return 'Ohne Kategorie'
    }
    return (
      <Group component="span" gap={6} wrap="nowrap">
        <CategoryIcon name={category.icon} size={16} />
        {category.name + suffix}
      </Group>
    )
  }

  return (
    <Stack gap={48}>
      <Group justify="space-between">
        <Title order={1}>Übersicht</Title>
        <Button component={Link} to="/import">
          Umsätze importieren
        </Button>
      </Group>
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
      {report && month >= 0 && <MonthSummary report={report} month={month} />}
      {overview && overview.accounts.length > 0 && (
        <Stack component="section" aria-labelledby="balances" gap={12}>
          <Title order={2} id="balances">
            Kontostände
          </Title>
          <Table.ScrollContainer minWidth={560}>
            <Table>
              <Table.Thead>
                <Table.Tr>
                  <Table.Th w="34%">Konto</Table.Th>
                  <Table.Th w="20%">Stand vom</Table.Th>
                  <Table.Th w="20%" className="amount">
                    Kontostand
                  </Table.Th>
                  <Table.Th w="26%" className="amount">
                    Inkl. Vormerkungen
                  </Table.Th>
                </Table.Tr>
              </Table.Thead>
              <Table.Tbody>
                {overview.accounts.map((account) => (
                  <Table.Tr key={account.id}>
                    <Table.Th scope="row" fw={600}>
                      {account.name}
                    </Table.Th>
                    <Table.Td c="dimmed">{formatDate(account.balanceDate)}</Table.Td>
                    <Table.Td className="amount">{formatMoney(account.balance)}</Table.Td>
                    <Table.Td className="amount">{formatMoney(account.projectedBalance)}</Table.Td>
                  </Table.Tr>
                ))}
              </Table.Tbody>
              <Table.Tfoot>
                <Table.Tr>
                  <Table.Th scope="row" colSpan={2}>
                    Gesamt
                  </Table.Th>
                  <Table.Td className="amount" fz={22}>
                    {formatMoney(overview.total)}
                  </Table.Td>
                  <Table.Td className="amount" fz={22}>
                    {formatMoney(overview.projectedTotal)}
                  </Table.Td>
                </Table.Tr>
              </Table.Tfoot>
            </Table>
          </Table.ScrollContainer>
        </Stack>
      )}
      <SimpleGrid minColWidth="min(100%, 380px)" autoFlow="auto-fit" spacing={56} verticalSpacing={48}>
        {uncertain && uncategorized && toCheck > 0 && (
          <EntryList
            title={toCheck === 1 ? '1 Zuordnung prüfen' : `${toCheck} Zuordnungen prüfen`}
            link={
              <Anchor component={Link} to={`/umsaetze?${uncertain.total > 0 ? 'uncertain' : 'uncategorized'}=true`}>
                Alle prüfen
              </Anchor>
            }
            entries={[...uncertain.transactions, ...uncategorized.transactions].slice(0, previewSize)}
            describe={(entry) => (entry.uncertain ? renderCategory(entry, '?') : entry.purpose)}
            status={(entry) =>
              entry.uncertain ? (
                <Badge color="orange">{entry.confidence} % sicher</Badge>
              ) : (
                <Badge>Ohne Kategorie</Badge>
              )
            }
          />
        )}
        {newest && newest.total > 0 && (
          <EntryList
            title="Letzte Umsätze"
            link={
              <Anchor component={Link} to="/umsaetze">
                Alle Umsätze
              </Anchor>
            }
            entries={newest.transactions}
            describe={(entry) => renderCategory(entry)}
            status={(entry) =>
              entry.pending ? <Badge>Vorgemerkt</Badge> : <Text c="dimmed">{formatDate(entry.bookingDate).slice(0, 6)}</Text>
            }
          />
        )}
      </SimpleGrid>
    </Stack>
  )
}

/** The content of an {@link EntryList}. */
interface EntryListProps {
  title: string
  /** Leads to the full list. */
  link: ReactNode
  entries: Transaction[]
  /** Returns the line below the counterparty. */
  describe: (entry: Transaction) => ReactNode
  /** Returns what stands between the counterparty and the amount. */
  status: (entry: Transaction) => ReactNode
}

/**
 * A short list of transactions and transfers.
 *
 * @param props - The entries and how to present them.
 * @returns The section with its heading and one row for each entry.
 */
function EntryList({ title, link, entries, describe, status }: EntryListProps) {
  return (
    <Stack component="section" aria-label={title} gap={12}>
      <Group justify="space-between" align="baseline">
        <Title order={2}>{title}</Title>
        {link}
      </Group>
      <Table>
        <Table.Tbody>
          {entries.map((entry) => (
            <Table.Tr key={entry.id}>
              <Table.Th scope="row" w="50%">
                <Text fw={600}>{entry.transferAccountName ?? entry.counterparty}</Text>
                <Text size="xs" c="dimmed">
                  {describe(entry)}
                </Text>
              </Table.Th>
              <Table.Td w="24%">{status(entry)}</Table.Td>
              <Table.Td w="26%" className="amount">
                {formatSignedMoney(entry.amount)}
              </Table.Td>
            </Table.Tr>
          ))}
        </Table.Tbody>
      </Table>
    </Stack>
  )
}

/** What a segment of the expense bar and its entry in the list of amounts stand for. */
interface ExpenseGroup {
  /** The id of the category, since names are not unique, or which other expenses these are. */
  key: number | 'uncategorized' | 'others'
  name: string
  icon: ReactNode
  /** The expenses in euros, zero or positive. */
  amount: number
}

/**
 * Collects what each top-level category cost in a month. A category with a surplus counts as income and costs nothing.
 *
 * @param report - The report of the month's year.
 * @param month - The month from 0 to 11.
 * @returns The expenses of every category and those without one, which add up to the month's expenses.
 */
function expensesByCategory(report: Report, month: number): ExpenseGroup[] {
  return [
    ...report.categories.map((category) => ({
      key: category.id,
      name: category.name,
      icon: <CategoryIcon name={category.icon} />,
      amount: Math.max(-category.months[month], 0),
    })),
    {
      key: 'uncategorized',
      name: 'Ohne Kategorie',
      icon: <IconQuestionMark size={18} aria-hidden="true" style={{ flexShrink: 0 }} />,
      amount: Math.max(-(report.uncategorizedExpenses?.months[month] ?? 0), 0),
    },
  ]
}

/**
 * Compares the income of a month with its expenses by category, and these with the previous month.
 *
 * @param props - The report and its month to show, from 0 to 11.
 * @returns The section with two bars to scale and the amounts of the largest categories.
 */
function MonthSummary({ report, month }: { report: Report; month: number }) {
  const [highlighted, setHighlighted] = useState<ExpenseGroup['key']>()
  const [today] = useState(() => new Date())
  const { data: lastYear } = useApi<Report>(month === 0 ? `/monthly-report?year=${report.year! - 1}` : null)

  const names = monthNames('long')
  const previousMonth = (month + 11) % 12
  const previousReport = month === 0 ? lastYear : report
  const previous = previousReport && expensesByCategory(previousReport, previousMonth)

  const sorted = expensesByCategory(report, month).sort((a, b) => b.amount - a.amount)
  const segments = sorted.slice(0, namedCategories).filter((group) => group.amount > 0)
  const namedKeys = new Set(segments.map((group) => group.key))
  const others = sorted.slice(namedCategories).reduce((sum, group) => sum + group.amount, 0)
  if (others > 0) {
    segments.push({
      key: 'others',
      name: 'Übrige Kategorien',
      icon: <IconDots size={18} aria-hidden="true" style={{ flexShrink: 0 }} />,
      amount: others,
    })
  }

  /**
   * Adds up what a segment's categories cost in the previous month.
   *
   * @param key - The key of the segment.
   * @returns The expenses in euros, or zero while the previous month is not loaded.
   */
  const previousAmount = (key: ExpenseGroup['key']) =>
    (previous ?? [])
      .filter((group) => (key === 'others' ? !namedKeys.has(group.key) : group.key === key))
      .reduce((sum, group) => sum + group.amount, 0)

  const income = report.income.months[month]
  const expenses = report.expenses.months[month]
  const net = report.net.months[month]
  const scale = Math.max(income, expenses)

  const isCurrent = report.year === today.getFullYear() && month === today.getMonth()
  const amount = formatMoney(Math.abs(net))
  const title = isCurrent
    ? `Im ${names[month]} ${net < 0 ? `fehlen bisher ${amount}` : `sind bisher ${amount} übrig`}`
    : `Im ${names[month]} ${report.year} ${net < 0 ? `fehlten ${amount}` : `blieben ${amount} übrig`}`

  return (
    <Stack component="section" aria-labelledby="month" gap={20}>
      <Group justify="space-between" align="baseline" gap="8px 24px">
        <Title order={2} id="month">
          {title}
        </Title>
        <Anchor component={Link} to="/monatsbericht">
          Monatsbericht öffnen
        </Anchor>
      </Group>
      <Stack gap={6}>
        <Group justify="space-between">
          Einnahmen <strong>{formatMoney(income)}</strong>
        </Group>
        <Box aria-hidden h={44} w={`${(income / scale) * 100}%`} bg="var(--income)" style={{ borderRadius: 6 }} />
        {/* The amounts follow as text. */}
        <Flex aria-hidden gap={2} h={72} mt={2} fw={650}>
          {segments.map((segment) => (
            <Box
              key={segment.key}
              className="barSegment"
              title={`${segment.name}: ${formatMoney(segment.amount)}`}
              onMouseEnter={() => setHighlighted(segment.key)}
              onMouseLeave={() => setHighlighted(undefined)}
              flex={`${segment.amount} 1 0`}
              bg="var(--expense)"
              c="var(--on-expense)"
              opacity={highlighted === undefined || highlighted === segment.key ? 1 : 0.35}
            >
              {segment.icon}
              <Box mx={6}>{segment.name}</Box>
            </Box>
          ))}
          {net > 0 && (
            <Box className="barSegment" flex={`${net} 1 0`} style={{ border: '2px dashed var(--edge)' }}>
              <Box mx={8}>Übrig</Box>
            </Box>
          )}
        </Flex>
        <Group justify="space-between">
          Ausgaben <strong>{formatMoney(expenses)}</strong>
        </Group>
      </Stack>
      <Box style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(230px, 1fr))', gap: '0 40px' }}>
        {segments.map((segment) => (
          <Group
            key={segment.key}
            onMouseEnter={() => setHighlighted(segment.key)}
            onMouseLeave={() => setHighlighted(undefined)}
            justify="space-between"
            align="flex-start"
            gap={12}
            py={11}
            fw={600}
            wrap="nowrap"
            style={{ borderBottom: '1px solid var(--line)' }}
          >
            <div>
              <Group component="span" gap={6} wrap="nowrap">
                {segment.icon}
                {segment.name}
              </Group>
              {previous && (
                <Text size="xs" c="dimmed">
                  {names[previousMonth]} {formatMoney(previousAmount(segment.key))}
                </Text>
              )}
            </div>
            <Text fw={600} style={{ whiteSpace: 'nowrap' }}>
              {formatMoney(segment.amount)}
            </Text>
          </Group>
        ))}
      </Box>
    </Stack>
  )
}
