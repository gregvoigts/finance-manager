import { Alert, Button, Group, Loader, Modal, Select, Stack, Table, Text, TextInput, Title } from '@mantine/core'
import { useState, type FormEvent } from 'react'
import { api } from './api'
import { categoryOptions, useCategories, type Category } from './categories'

type Action = { kind: 'create' } | { kind: 'edit' | 'delete'; category: Category }

export function CategoriesPage() {
  const { categories, error, reload } = useCategories()
  const [action, setAction] = useState<Action>()

  return (
    <Stack>
      <Group justify="space-between">
        <Title order={2}>Kategorien</Title>
        <Button onClick={() => setAction({ kind: 'create' })}>Kategorie anlegen</Button>
      </Group>
      {error && <Alert color="red">{error}</Alert>}
      {!categories && !error && <Loader aria-label="Wird geladen" />}
      {categories?.length === 0 && <Text>Du hast noch keine Kategorien.</Text>}
      {categories && categories.length > 0 && (
        <Table.ScrollContainer minWidth={480}>
          <Table>
            <Table.Thead>
              <Table.Tr>
                <Table.Th>Name</Table.Th>
                <Table.Th ta="right">Umsätze</Table.Th>
                <Table.Th aria-label="Aktionen" />
              </Table.Tr>
            </Table.Thead>
            <Table.Tbody>
              {categories.map((category) => (
                <Table.Tr key={category.id}>
                  <Table.Td pl={category.parentId === null ? undefined : 'xl'}>{category.name}</Table.Td>
                  <Table.Td ta="right">{category.transactionCount}</Table.Td>
                  <Table.Td>
                    <Group justify="flex-end" gap="xs" wrap="nowrap">
                      <Button size="xs" variant="default" onClick={() => setAction({ kind: 'edit', category })}>
                        Bearbeiten
                      </Button>
                      <Button size="xs" variant="default" onClick={() => setAction({ kind: 'delete', category })}>
                        Löschen
                      </Button>
                    </Group>
                  </Table.Td>
                </Table.Tr>
              ))}
            </Table.Tbody>
          </Table>
        </Table.ScrollContainer>
      )}
      {action && categories && (
        <ActionModal
          action={action}
          categories={categories}
          onClose={() => setAction(undefined)}
          onSaved={reload}
        />
      )}
    </Stack>
  )
}

const titles = { create: 'Kategorie anlegen', edit: 'Kategorie bearbeiten', delete: 'Kategorie löschen' }

function ActionModal({
  action,
  categories,
  onClose,
  onSaved,
}: {
  action: Action
  categories: Category[]
  onClose: () => void
  onSaved: () => Promise<void>
}) {
  const category = action.kind === 'create' ? undefined : action.category
  const [name, setName] = useState(category?.name ?? '')
  const [parentId, setParentId] = useState(category?.parentId ? String(category.parentId) : null)
  const [error, setError] = useState<string>()
  const [busy, setBusy] = useState(false)
  const hasChildren = categories.some((other) => category && other.parentId === category.id)

  function send() {
    const body = { name, parentId: parentId ? Number(parentId) : null }
    switch (action.kind) {
      case 'create':
        return api('/categories', 'POST', body)
      case 'edit':
        return api(`/categories/${action.category.id}`, 'PUT', body)
      case 'delete':
        return api(`/categories/${action.category.id}`, 'DELETE')
    }
  }

  async function submit(event: FormEvent) {
    event.preventDefault()
    setBusy(true)
    setError(undefined)
    try {
      await send()
      await onSaved()
      onClose()
    } catch (e) {
      setError((e as Error).message)
      setBusy(false)
    }
  }

  return (
    <Modal opened onClose={onClose} title={titles[action.kind]} closeButtonProps={{ 'aria-label': 'Schließen' }}>
      <Stack component="form" onSubmit={submit}>
        {action.kind === 'delete' ? (
          <>
            <Text>Möchtest du die Kategorie „{action.category.name}“ löschen?</Text>
            {action.category.transactionCount > 0 && (
              <Text>Umsätze, die ihre Zuordnung verlieren: {action.category.transactionCount}</Text>
            )}
            {hasChildren && <Text>Ihre Unterkategorien bleiben erhalten und rücken auf die oberste Ebene.</Text>}
          </>
        ) : (
          <>
            <TextInput
              label="Name"
              value={name}
              onChange={(event) => setName(event.currentTarget.value)}
              maxLength={100}
              required
              data-autofocus
            />
            <Select
              label="Übergeordnete Kategorie"
              description={hasChildren && 'Nicht möglich, solange die Kategorie selbst Unterkategorien hat.'}
              placeholder="Keine"
              data={categoryOptions(categories.filter((other) => other.parentId === null && other.id !== category?.id))}
              value={parentId}
              onChange={setParentId}
              disabled={hasChildren}
              clearable
            />
          </>
        )}
        {error && <Alert color="red">{error}</Alert>}
        <Button type="submit" color={action.kind === 'delete' ? 'red' : undefined} loading={busy}>
          {action.kind === 'delete' ? 'Löschen' : 'Speichern'}
        </Button>
      </Stack>
    </Modal>
  )
}
