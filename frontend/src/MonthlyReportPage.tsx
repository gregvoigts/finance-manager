import { BarChart } from '@mantine/charts'
import { Alert, Checkbox, Group, Loader, Select, Stack, Table, Text, Title } from '@mantine/core'
import { type CSSProperties, useEffect, useState } from 'react'
import { formatMoney, useOverview } from './accounts'
import { api } from './api'

interface Row {
  /** One amount for each month from January to December. */
  months: number[]
  total: number
}

interface CategoryRow extends Row {
  name: string
  /** A subcategory without a name holds the transactions assigned to the parent itself. */
  subcategories: (Row & { name: string | null })[]
}

interface Report {
  /** The years with transactions, newest first. */
  years: number[]
  year: number | null
  income: Row
  /** Positive, unlike the expenses of a category. */
  expenses: Row
  net: Row
  categories: CategoryRow[]
  uncategorizedIncome: Row | null
  uncategorizedExpenses: Row | null
}

const monthNames = Array.from({ length: 12 }, (_, month) =>
  new Date(Date.UTC(2000, month)).toLocaleDateString('de-DE', { month: 'short', timeZone: 'UTC' }),
)

const wholeEuro = new Intl.NumberFormat('de-DE', { style: 'currency', currency: 'EUR', maximumFractionDigits: 0 })

// Checked for colour blindness and for contrast with both backgrounds.
const series = [
  { name: 'income', label: 'Einnahmen', color: 'light-dark(#257de0, #338ced)' },
  { name: 'expenses', label: 'Ausgaben', color: 'light-dark(#f47230, #e76624)' },
]

/** Keeps the names visible while the months scroll. */
const nameColumn: CSSProperties = { position: 'sticky', left: 0, background: 'var(--mantine-color-body)' }

const byName = (a: { name: string | null }, b: { name: string | null }) =>
  a.name === null ? 1 : b.name === null ? -1 : a.name.localeCompare(b.name, 'de')

export function MonthlyReportPage() {
  const { overview, error: accountsError } = useOverview()
  const [year, setYear] = useState<string | null>(null)
  const [hidden, setHidden] = useState<string[]>([])
  const [report, setReport] = useState<Report>()
  const [error, setError] = useState<string>()

  const query = new URLSearchParams(hidden.map((id) => ['hiddenAccountId', id]))
  if (year) {
    query.set('year', year)
  }
  const queryText = query.toString()

  useEffect(() => {
    // A slow answer must not replace the one to a newer query.
    let outdated = false
    api<Report>(`/monthly-report?${queryText}`)
      .then((result) => {
        if (!outdated) {
          setReport(result)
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
  }, [queryText])

  const accountIds = overview?.accounts.map((account) => String(account.id)) ?? []
  const errorText = error ?? accountsError

  return (
    <Stack>
      <Title order={2}>Monatsbericht</Title>
      {errorText && <Alert color="red">{errorText}</Alert>}
      {!report && !error && <Loader aria-label="Wird geladen" />}
      {report?.years.length === 0 && <Text>Es gibt noch keine Umsätze.</Text>}
      {report && report.years.length > 0 && (
        <>
          <Group align="flex-start" gap="xl">
            <Select
              label="Jahr"
              w={110}
              data={report.years.map(String)}
              value={year ?? String(report.year)}
              onChange={setYear}
              allowDeselect={false}
            />
            <Checkbox.Group
              label="Konten"
              value={accountIds.filter((id) => !hidden.includes(id))}
              onChange={(shown) => setHidden(accountIds.filter((id) => !shown.includes(id)))}
            >
              <Group mt="xs">
                {overview?.accounts.map((account) => (
                  <Checkbox key={account.id} value={String(account.id)} label={account.name} />
                ))}
              </Group>
            </Checkbox.Group>
          </Group>
          {report.categories.length > 0 || report.uncategorizedIncome || report.uncategorizedExpenses ? (
            <ReportFigures report={report} />
          ) : (
            <Text role="status">
              {accountIds.length > 0 && hidden.length === accountIds.length
                ? 'Alle Konten sind ausgeblendet.'
                : `Die gewählten Konten haben ${report.year} keine Umsätze.`}
            </Text>
          )}
        </>
      )}
    </Stack>
  )
}

function ReportFigures({ report }: { report: Report }) {
  const negative = ({ months, total }: Row): Row => ({ months: months.map((amount) => -amount), total: -total })

  return (
    <>
      <BarChart
        h={300}
        role="group"
        aria-label={`Einnahmen und Ausgaben ${report.year} je Monat, Zahlen in der Tabelle darunter`}
        data={monthNames.map((month, index) => ({
          month,
          income: report.income.months[index],
          expenses: report.expenses.months[index],
        }))}
        dataKey="month"
        series={series}
        withLegend
        legendProps={{ itemSorter: null }}
        valueFormatter={formatMoney}
        yAxisProps={{ width: 80, tickFormatter: (amount: number) => wholeEuro.format(amount) }}
        barChartProps={{ barGap: 2 }}
        barProps={{ radius: [4, 4, 0, 0] }}
        maxBarWidth={24}
        strokeDasharray="0"
      />
      <Text size="sm" c="dimmed">
        In der Tabelle sind Ausgaben negativ. Erstattungen mindern die Ausgaben ihrer Kategorie. Überwiegen in einem Monat
        die Eingänge einer Kategorie samt Unterkategorien, zählt der Überschuss als Einnahme. Umbuchungen zählen nicht.
      </Text>
      <Table.ScrollContainer minWidth={1300}>
        <Table style={{ fontVariantNumeric: 'tabular-nums' }}>
          <Table.Thead>
            <Table.Tr>
              <Table.Th style={nameColumn}>Kategorie</Table.Th>
              {[...monthNames, 'Gesamt'].map((name) => (
                <Table.Th key={name} ta="right">
                  {name}
                </Table.Th>
              ))}
            </Table.Tr>
          </Table.Thead>
          <Table.Tbody>
            {[...report.categories].sort(byName).map((category, index) => [
              <FigureRow key={index} name={category.name} row={category} />,
              ...[...category.subcategories]
                .sort(byName)
                .map((row, subIndex) => (
                  <FigureRow key={`${index}-${subIndex}`} name={row.name ?? 'Ohne Unterkategorie'} row={row} sub />
                )),
            ])}
            {report.uncategorizedIncome && (
              <FigureRow name="Ohne Kategorie: Einnahmen" row={report.uncategorizedIncome} />
            )}
            {report.uncategorizedExpenses && (
              <FigureRow name="Ohne Kategorie: Ausgaben" row={report.uncategorizedExpenses} />
            )}
          </Table.Tbody>
          <Table.Tfoot style={{ borderTop: '2px solid var(--table-border-color)' }}>
            <FigureRow name="Einnahmen" row={report.income} bold />
            <FigureRow name="Ausgaben" row={negative(report.expenses)} bold />
            <FigureRow name="Differenz" row={report.net} bold />
          </Table.Tfoot>
        </Table>
      </Table.ScrollContainer>
    </>
  )
}

function FigureRow({ name, row, sub, bold }: { name: string; row: Row; sub?: boolean; bold?: boolean }) {
  return (
    <Table.Tr fw={bold ? 700 : undefined}>
      <Table.Th scope="row" fw="inherit" pl={sub ? 'xl' : undefined} style={nameColumn}>
        {name}
      </Table.Th>
      {[...row.months, row.total].map((amount, index) => (
        <Table.Td key={index} ta="right" style={{ whiteSpace: 'nowrap' }}>
          {amount === 0 ? '–' : formatMoney(amount)}
        </Table.Td>
      ))}
    </Table.Tr>
  )
}
