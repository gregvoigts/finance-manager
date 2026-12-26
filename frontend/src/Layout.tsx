import { AppShell, Burger, Button, Group, NavLink, Text, Title } from '@mantine/core'
import { useDisclosure } from '@mantine/hooks'
import type { ReactNode } from 'react'
import { Link, Route, Routes, useLocation } from 'react-router'
import { AccountsPage } from './AccountsPage'
import { AiSettingsPage } from './AiSettingsPage'
import { api } from './api'
import { CategoriesPage } from './CategoriesPage'
import { ImportPage } from './ImportPage'
import { MonthlyReportPage } from './MonthlyReportPage'
import { OverviewPage } from './OverviewPage'
import { TransactionsPage } from './TransactionsPage'

/** Every page of the app, in navigation order. */
const pages: { path: string; label: string; element: ReactNode }[] = [
  { path: '/', label: 'Übersicht', element: <OverviewPage /> },
  { path: '/umsaetze', label: 'Umsätze', element: <TransactionsPage /> },
  { path: '/monatsbericht', label: 'Monatsbericht', element: <MonthlyReportPage /> },
  { path: '/import', label: 'Import', element: <ImportPage /> },
  { path: '/konten', label: 'Konten', element: <AccountsPage /> },
  { path: '/kategorien', label: 'Kategorien', element: <CategoriesPage /> },
  { path: '/ki-einstellungen', label: 'KI-Einstellungen', element: <AiSettingsPage /> },
]

/** The frame around all pages once the user is logged in. */
export function Layout({ userName }: { userName: string }) {
  const [navOpened, nav] = useDisclosure()
  const { pathname } = useLocation()

  async function logOut() {
    try {
      await api('/logout', 'POST')
      window.location.assign('/')
    } catch (e) {
      window.alert((e as Error).message)
    }
  }

  return (
    <AppShell
      header={{ height: 56 }}
      navbar={{ width: 220, breakpoint: 'sm', collapsed: { mobile: !navOpened } }}
      padding="md"
    >
      <AppShell.Header>
        <Group h="100%" px="md" justify="space-between" wrap="nowrap">
          <Group wrap="nowrap">
            <Burger opened={navOpened} onClick={nav.toggle} hiddenFrom="sm" size="sm" aria-label="Navigation" />
            <Title order={1} size="h3">
              Finance Manager
            </Title>
          </Group>
          <Group wrap="nowrap">
            <Text visibleFrom="sm">{userName}</Text>
            <Button variant="default" onClick={logOut}>
              Abmelden
            </Button>
          </Group>
        </Group>
      </AppShell.Header>
      <AppShell.Navbar p="xs">
        {pages.map(({ path, label }) => (
          <NavLink
            key={path}
            component={Link}
            to={path}
            label={label}
            active={pathname === path}
            aria-current={pathname === path ? 'page' : undefined}
            onClick={nav.close}
          />
        ))}
      </AppShell.Navbar>
      <AppShell.Main>
        <Routes>
          {pages.map(({ path, element }) => (
            <Route key={path} path={path} element={element} />
          ))}
          <Route path="*" element={<Text>Diese Seite gibt es nicht.</Text>} />
        </Routes>
      </AppShell.Main>
    </AppShell>
  )
}
