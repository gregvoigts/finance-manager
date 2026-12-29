import { BarChart } from '@mantine/charts'
import { Alert, Anchor, Box, Checkbox, Group, Loader, Select, Stack, Table, Text, Title } from '@mantine/core'
import { useState } from 'react'
import { Link, useSearchParams } from 'react-router'
import { formatMoney, useOverview } from './accounts'
import { useApi } from './api'
import { CategoryIcon } from './categoryIcons'
import { hasFigures, monthNames, type Report, type Row } from './report'

const months = monthNames('short')
const longMonths = monthNames('long')

const wholeEuro = new Intl.NumberFormat('de-DE', { style: 'currency', currency: 'EUR', maximumFractionDigits: 0 })

const series = [
  { name: 'income', label: 'Einnahmen', color: 'var(--income)' },
  { name: 'expenses', label: 'Ausgaben', color: 'var(--expense)' },
]

/**
 * Sorts rows by their yearly total, the largest first and a row without a name last.
 *
 * @param a - The first row.
 * @param b - The second row.
 * @returns A negative number if the first row comes first, a positive one if the second does.
 */
const bySize = (a: Row & { name: string | null }, b: Row & { name: string | null }) =>
  a.name === null ? 1 : b.name === null ? -1 : Math.abs(b.total) - Math.abs(a.total)

/**
 * Shows the income and expenses of a year by month and category. The user chooses the year and the accounts. The address
 * holds both unless they are the default, so that Back returns to the same report.
 *
 * @returns The page.
 */
export function MonthlyReportPage() {
  const { overview, error: accountsError } = useOverview()
  const [searchParams, setSearchParams] = useSearchParams()
  const year = searchParams.get('year')
  const hidden = searchParams.getAll('hiddenAccountId')

  const query = new URLSearchParams(hidden.map((id) => ['hiddenAccountId', id]))
  if (year) {
    query.set('year', year)
  }
  const { data: report, error } = useApi<Report>(`/monthly-report?${query}`)

  const accountIds = overview?.accounts.map((account) => String(account.id)) ?? []
  const visibleIds = accountIds.filter((id) => !hidden.includes(id))
  const errorText = error ?? accountsError
  // The links need the visible accounts.
  const ready = report && (overview || hidden.length === 0)

  /**
   * Changes the year or the hidden accounts. Replaces the history entry, so that one Back leaves the page.
   *
   * @param name - The parameter to change, named alike in the address and in the backend's API.
   * @param values - Its new values, empty for the default.
   */
  function changeParameter(name: 'year' | 'hiddenAccountId', values: string[]) {
    const next = new URLSearchParams(searchParams)
    next.delete(name)
    values.forEach((value) => next.append(name, value))
    setSearchParams(next, { replace: true })
  }

  return (
    <Stack gap={36}>
      <Group justify="space-between" gap="20px 32px">
        <Title order={1}>Monatsbericht</Title>
        {report && report.years.length > 0 && (
          <Group gap="12px 24px">
            <Checkbox.Group
              aria-label="Konten"
              value={visibleIds}
              onChange={(shown) => changeParameter('hiddenAccountId', accountIds.filter((id) => !shown.includes(id)))}
            >
              <Group gap="12px 24px">
                {overview?.accounts.map((account) => (
                  <Checkbox key={account.id} value={String(account.id)} label={account.name} />
                ))}
              </Group>
            </Checkbox.Group>
            <Select
              aria-label="Jahr"
              w={110}
              data={report.years.map(String)}
              value={year ?? String(report.year)}
              onChange={(value) => changeParameter('year', value && value !== String(report.years[0]) ? [value] : [])}
              allowDeselect={false}
            />
          </Group>
        )}
      </Group>
      {errorText && <Alert color="red">{errorText}</Alert>}
      {!ready && !errorText && <Loader aria-label="Wird geladen" />}
      {report?.years.length === 0 && <Text>Es gibt noch keine Umsätze.</Text>}
      {ready &&
        report.years.length > 0 &&
        (report.categories.length > 0 || report.uncategorizedIncome || report.uncategorizedExpenses ? (
          <>
            <ReportChart report={report} />
            <ReportTable report={report} accountIds={visibleIds.length < accountIds.length ? visibleIds : []} />
          </>
        ) : (
          <Text role="status">
            {accountIds.length > 0 && visibleIds.length === 0
              ? 'Alle Konten sind ausgeblendet.'
              : `Die gewählten Konten haben ${report.year} keine Umsätze.`}
          </Text>
        ))}
    </Stack>
  )
}

/**
 * Compares the income and expenses of each month. The heading names the figures of the month that is pointed at or
 * selected with the arrow keys.
 *
 * @param props - The report to show.
 * @returns The section with heading, legend and chart.
 */
function ReportChart({ report }: { report: Report }) {
  // The chart's tooltip is rendered into the heading.
  const [heading, setHeading] = useState<HTMLElement | null>(null)

  return (
    <Stack component="section" aria-label="Einnahmen und Ausgaben" gap={16}>
      <Group justify="space-between" gap="12px 24px">
        <Title order={2} ref={setHeading} aria-live="polite" />
        <Group gap={20}>
          {series.map(({ name, label, color }) => (
            <Group key={name} gap={8}>
              <Box w={14} h={14} bg={color} style={{ borderRadius: 4 }} />
              {label}
            </Group>
          ))}
        </Group>
      </Group>
      <Box style={{ overflowX: 'auto' }}>
        <BarChart
          h={290}
          miw={720}
          role="group"
          aria-label={`Einnahmen und Ausgaben ${report.year} je Monat, Zahlen in der Tabelle darunter`}
          data={months.map((month, index) => ({
            month,
            income: report.income.months[index],
            expenses: report.expenses.months[index],
          }))}
          dataKey="month"
          series={series}
          withTooltip={heading !== null}
          tooltipProps={{
            portal: heading,
            wrapperStyle: { visibility: 'visible' },
            cursor: { fill: 'var(--sunken)', stroke: 'none' },
            content: ({ active, label }) => {
              const month = months.indexOf(String(label))
              return active && month >= 0
                ? `${label}: ${formatMoney(report.income.months[month])} eingenommen, ${formatMoney(report.expenses.months[month])} ausgegeben`
                : 'Einnahmen und Ausgaben'
            },
          }}
          gridColor="var(--line)"
          textColor="dimmed"
          xAxisProps={{
            axisLine: { stroke: 'var(--edge)' },
            tick: ({ x, y, payload }) => {
              const filled = hasFigures(report, months.indexOf(payload.value))
              return (
                <text
                  x={x}
                  y={y}
                  dy={14}
                  textAnchor="middle"
                  fontSize={15}
                  fontWeight={filled ? 600 : 400}
                  fill={`var(--mantine-color-${filled ? 'text' : 'dimmed'})`}
                >
                  {payload.value}
                </text>
              )
            },
          }}
          yAxisProps={{ width: 74, tickCount: 4, tickFormatter: (amount: number) => wholeEuro.format(amount) }}
          barChartProps={{ barGap: 2, margin: { top: 10 } }}
          barProps={{ radius: [4, 4, 0, 0] }}
          maxBarWidth={24}
          strokeDasharray="0"
        />
      </Box>
    </Stack>
  )
}

/**
 * Lists the amounts of all categories by month, first those with a yearly surplus, then the others. Each amount links to
 * its transactions.
 *
 * @param props - The report to show and the ids of the accounts it covers, empty for all.
 * @returns The section with the table. Months without figures are left out unless the user asks for them.
 */
function ReportTable({ report, accountIds }: { report: Report; accountIds: string[] }) {
  const [showAll, setShowAll] = useState(false)
  const shown = months.map((_, index) => index).filter((index) => showAll || hasFigures(report, index))
  const categories = [...report.categories].sort(bySize)
  const expenses = {
    months: report.expenses.months.map((amount) => -amount),
    total: -report.expenses.total,
  }
  const common = { year: Number(report.year), accountIds, shown }

  /**
   * Renders the rows of categories and their subcategories.
   *
   * @param rows - The categories in display order.
   * @returns One row for each category, directly followed by its subcategories.
   */
  const renderCategories = (rows: Report['categories']) =>
    rows.map((category) => [
      <FigureRow
        key={category.id}
        {...common}
        name={category.name}
        icon={category.icon}
        row={category}
        filters={{ categoryId: String(category.id) }}
      />,
      ...[...category.subcategories]
        .sort(bySize)
        .map((row) => (
          <FigureRow
            key={row.id ?? `${category.id}-own`}
            {...common}
            name={row.name ?? 'Ohne Unterkategorie'}
            icon={row.icon}
            parentName={category.name}
            row={row}
            filters={
              row.id === null
                ? { categoryId: String(category.id), withoutSubcategories: 'true' }
                : { categoryId: String(row.id) }
            }
            kind="sub"
          />
        )),
    ])

  return (
    <Stack component="section" aria-labelledby="by-category" gap={12}>
      <Group justify="space-between" gap="8px 24px" mih={44}>
        <Title order={2} id="by-category">
          Nach Kategorien
        </Title>
        <Checkbox
          label="Monate ohne Umsätze zeigen"
          checked={showAll}
          onChange={(event) => setShowAll(event.currentTarget.checked)}
        />
      </Group>
      <Table.ScrollContainer minWidth={300 + 105 * shown.length}>
        <Table>
          <Table.Thead>
            <Table.Tr>
              <Table.Th className="nameColumn">Kategorie</Table.Th>
              {[...shown.map((index) => months[index]), 'Gesamt'].map((name) => (
                <Table.Th key={name} className="amount">
                  {name}
                </Table.Th>
              ))}
            </Table.Tr>
          </Table.Thead>
          <Table.Tbody>
            {renderCategories(categories.filter((category) => category.total > 0))}
            {report.uncategorizedIncome && (
              <FigureRow
                {...common}
                name="Ohne Kategorie"
                row={report.uncategorizedIncome}
                filters={{ uncategorized: 'true', type: 'income' }}
              />
            )}
            <FigureRow {...common} name="Einnahmen" row={report.income} filters={{ type: 'income' }} kind="subtotal" />
            {renderCategories(categories.filter((category) => category.total <= 0))}
            {report.uncategorizedExpenses && (
              <FigureRow
                {...common}
                name="Ohne Kategorie"
                row={report.uncategorizedExpenses}
                filters={{ uncategorized: 'true', type: 'expense' }}
              />
            )}
            <FigureRow {...common} name="Ausgaben" row={expenses} filters={{ type: 'expense' }} kind="subtotal" />
          </Table.Tbody>
          <Table.Tfoot>
            <FigureRow {...common} name="Übrig" row={report.net} />
          </Table.Tfoot>
        </Table>
      </Table.ScrollContainer>
      <Text size="xs" c="dimmed" maw="78ch">
        Ausgaben sind negativ. Erstattungen mindern die Ausgaben ihrer Kategorie. Überwiegen in einem Monat die Eingänge
        einer Kategorie samt Unterkategorien, zählt der Überschuss als Einnahme. Umbuchungen zählen nicht.
      </Text>
    </Stack>
  )
}

/** The content of a {@link FigureRow}. */
interface FigureRowProps {
  name: string
  /** The stored name of the category's icon. Null or undefined if the row is not a category. */
  icon?: string | null
  /** The category that a subcategory belongs to. */
  parentName?: string
  row: Row
  /** Select the row's transactions in the list, beside period and accounts. Without them, the amounts are no links. */
  filters?: Record<string, string>
  year: number
  /** The accounts that the amounts cover, empty for all. */
  accountIds: string[]
  /** The months to show, from 0 to 11. */
  shown: number[]
  /** Indents a subcategory and emphasises a subtotal. */
  kind?: 'sub' | 'subtotal'
}

/**
 * One table row with the amounts of the shown months and the total of the year, each a link to its transactions.
 *
 * @param props - The row's label and figures, what they cover, and what kind of row it is.
 * @returns The table row, with a dash for each amount of zero.
 */
function FigureRow({ name, icon, parentName, row, filters, year, accountIds, shown, kind }: FigureRowProps) {
  /**
   * Renders one amount of the row.
   *
   * @param amount - The amount in euros.
   * @param month - Its month from 0 to 11, or null for the whole year.
   * @returns A dash for zero, the bare amount in a row without filters, otherwise a link to the transaction list.
   */
  const renderAmount = (amount: number, month: number | null) => {
    if (amount === 0) {
      return '–'
    }
    if (!filters) {
      return formatMoney(amount)
    }
    // Day 0 is the last day of the month before.
    const [from, to] = [Date.UTC(year, month ?? 0), Date.UTC(year, (month ?? 11) + 1, 0)].map((day) =>
      new Date(day).toISOString().slice(0, 10),
    )
    const query = new URLSearchParams({ ...filters, from, to })
    accountIds.forEach((id) => query.append('accountId', id))
    const rowName = parentName ? `${parentName} › ${name}` : name
    const period = month === null ? year : `${longMonths[month]} ${year}`
    return (
      <Anchor
        component={Link}
        to={`/umsaetze?${query}`}
        inherit
        aria-label={`${rowName}, ${period}: ${formatMoney(amount)}`}
      >
        {formatMoney(amount)}
      </Anchor>
    )
  }

  return (
    <Table.Tr className={kind === 'subtotal' ? kind : undefined}>
      <Table.Th scope="row" className="nameColumn" pl={kind === 'sub' ? 24 : undefined} c={kind === 'sub' ? 'dimmed' : undefined}>
        <Group gap={10} wrap="nowrap">
          {icon && <CategoryIcon name={icon} />}
          {name}
        </Group>
      </Table.Th>
      {shown.map((index) => (
        <Table.Td key={index} className="amount">
          {renderAmount(row.months[index], index)}
        </Table.Td>
      ))}
      <Table.Td className="amount" fw={kind === 'subtotal' ? undefined : 650}>
        {renderAmount(row.total, null)}
      </Table.Td>
    </Table.Tr>
  )
}
