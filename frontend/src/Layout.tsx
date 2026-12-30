import { Box, Button, Flex, Group, NavLink, Stack, Text } from '@mantine/core'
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

/** Every page of the app, in navigation order. The icon is an SVG path in a square of 20 units. */
const pages: { path: string; label: string; icon: string; element: ReactNode }[] = [
  {
    path: '/',
    label: 'Übersicht',
    icon: 'M3 9.5 10 3.5l7 6V16a1 1 0 0 1-1 1h-3.5v-5h-5v5H4a1 1 0 0 1-1-1z',
    element: <OverviewPage />,
  },
  { path: '/umsaetze', label: 'Umsätze', icon: 'M3 5h14M3 10h14M3 15h9', element: <TransactionsPage /> },
  {
    path: '/monatsbericht',
    label: 'Monatsbericht',
    icon: 'M3 17h14M5.5 13.5v-4M10 13.5v-9M14.5 13.5v-6',
    element: <MonthlyReportPage />,
  },
  {
    path: '/import',
    label: 'Import',
    icon: 'M10 3v9M6.5 8.8 10 12.3l3.5-3.5M3.5 13v3a1 1 0 0 0 1 1h11a1 1 0 0 0 1-1v-3',
    element: <ImportPage />,
  },
  {
    path: '/konten',
    label: 'Konten',
    icon: 'M3 5.5h14a.5.5 0 0 1 .5.5v8.5a.5.5 0 0 1-.5.5H3a.5.5 0 0 1-.5-.5V6a.5.5 0 0 1 .5-.5zM2.5 9h15',
    element: <AccountsPage />,
  },
  {
    path: '/kategorien',
    label: 'Kategorien',
    icon: 'M3 3.5h6.5l7.5 7.5-6 6-8-8zM6.5 7h.01',
    element: <CategoriesPage />,
  },
  {
    path: '/ki-einstellungen',
    label: 'KI-Einstellungen',
    icon: 'M3 6h7M14 6h3M12 4v4M3 14h3M10 14h7M8 12v4',
    element: <AiSettingsPage />,
  },
]

/**
 * The frame around all pages once the user is logged in. The navigation is beside the page, or above it on narrow
 * screens.
 *
 * @param props - The name of the logged-in user.
 * @returns The navigation and the page that belongs to the current address.
 */
export function Layout({ userName }: { userName: string }) {
  const { pathname } = useLocation()

  /** Ends the session and loads the login page, or shows why that failed. */
  async function logOut() {
    try {
      await api('/logout', 'POST')
      window.location.assign('/')
    } catch (e) {
      window.alert((e as Error).message)
    }
  }

  return (
    <Flex className="layout" wrap="wrap" mih="100vh">
      <Box flex="1 1 248px" bg="var(--page)">
        <Stack gap={28} p="32px 20px" pos="sticky" top={0}>
          <Group gap={12} px={14} fz={18} fw={700} lts="-0.01em">
            <svg width="26" height="26" viewBox="0 0 26 26" aria-hidden="true">
              <rect x="1" y="4" width="24" height="7" rx="2" fill="var(--income)" />
              <rect x="1" y="15" width="15" height="7" rx="2" fill="var(--expense)" />
            </svg>
            Finance Manager
          </Group>
          <Flex component="nav" aria-label="Hauptnavigation" wrap="wrap" gap={4}>
            {pages.map(({ path, label, icon }) => (
              <NavLink
                key={path}
                component={Link}
                to={path}
                label={label}
                leftSection={
                  <svg
                    width="20"
                    height="20"
                    viewBox="0 0 20 20"
                    fill="none"
                    stroke="currentColor"
                    strokeWidth="1.7"
                    strokeLinecap="round"
                    strokeLinejoin="round"
                    aria-hidden="true"
                  >
                    <path d={icon} />
                  </svg>
                }
                variant="filled"
                active={pathname === path}
                aria-current={pathname === path ? 'page' : undefined}
              />
            ))}
          </Flex>
          <Group justify="space-between" gap="xs" pt={16} pl={14} style={{ borderTop: '1px solid var(--line)' }}>
            <Text fw={600}>{userName}</Text>
            <Button variant="subtle" onClick={logOut}>
              Abmelden
            </Button>
          </Group>
        </Stack>
      </Box>
      <Box component="main" flex="999 1 560px" miw={0} p="40px clamp(20px, 4vw, 56px) 56px">
        <Routes>
          {pages.map(({ path, element }) => (
            <Route key={path} path={path} element={element} />
          ))}
          <Route path="*" element={<Text>Diese Seite gibt es nicht.</Text>} />
        </Routes>
      </Box>
    </Flex>
  )
}
