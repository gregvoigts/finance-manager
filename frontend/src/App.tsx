import { AppShell, Group, Text, Title } from '@mantine/core'

export function App() {
  return (
    <AppShell header={{ height: 56 }} padding="md">
      <AppShell.Header>
        <Group h="100%" px="md">
          <Title order={1} size="h3">
            Finance Manager
          </Title>
        </Group>
      </AppShell.Header>
      <AppShell.Main>
        <Text>Hier entsteht deine Finanzübersicht.</Text>
      </AppShell.Main>
    </AppShell>
  )
}
