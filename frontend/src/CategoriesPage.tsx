import {
  Alert,
  Button,
  Flex,
  Group,
  Loader,
  Modal,
  Stack,
  Table,
  Text,
  TextInput,
  Title,
} from '@mantine/core'
import { useState, type FormEvent } from 'react'
import { api } from './api'
import { categoryOptions, useCategories, type Category } from './categories'
import { CategorySelect } from './CategorySelect'
import { CategoryIcon, categoryIconChoices } from './categoryIcons'

/**
 * Lists the categories beside a form that creates or edits one.
 *
 * @returns The page.
 */
export function CategoriesPage() {
  const { categories, error, reload } = useCategories()
  const [editing, setEditing] = useState<Category>()
  const [deleting, setDeleting] = useState<Category>()

  return (
    <Stack gap={32}>
      <Title order={1}>Kategorien</Title>
      {error && <Alert color="red">{error}</Alert>}
      {!categories && !error && <Loader aria-label="Wird geladen" />}
      {categories && (
        <Flex wrap="wrap" gap="40px 56px" align="flex-start">
          <Stack component="section" aria-label="Alle Kategorien" flex="3 1 480px" miw={0}>
            {categories.length === 0 ? (
              <Text>Du hast noch keine Kategorien.</Text>
            ) : (
              <Table.ScrollContainer minWidth={460}>
                <Table>
                  <Table.Thead>
                    <Table.Tr>
                      <Table.Th w="46%">Name</Table.Th>
                      <Table.Th w="16%" className="amount">
                        Umsätze
                      </Table.Th>
                      <Table.Th w="38%" aria-label="Aktionen" />
                    </Table.Tr>
                  </Table.Thead>
                  <Table.Tbody>
                    {categories.map((category) => (
                      <Table.Tr key={category.id}>
                        <Table.Th
                          scope="row"
                          py={5}
                          pl={category.parentId === null ? undefined : 24}
                          fw={category.parentId === null ? 600 : undefined}
                          c={category.parentId === null ? undefined : 'dimmed'}
                        >
                          <Group gap={10} wrap="nowrap">
                            <CategoryIcon name={category.icon} />
                            {category.name}
                          </Group>
                        </Table.Th>
                        <Table.Td py={5} className="amount">
                          {categories
                            .filter((other) => other.id === category.id || other.parentId === category.id)
                            .reduce((sum, other) => sum + other.transactionCount, 0)}
                        </Table.Td>
                        <Table.Td py={5} pr={0}>
                          <Group justify="flex-end" gap={4} wrap="nowrap">
                            <Button
                              variant="subtle"
                              onClick={() => setEditing(category)}
                              aria-label={`${category.name} bearbeiten`}
                            >
                              Bearbeiten
                            </Button>
                            <Button
                              variant="subtle"
                              color="red"
                              onClick={() => setDeleting(category)}
                              aria-label={`${category.name} löschen`}
                            >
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
          </Stack>
          <CategoryForm
            key={editing?.id ?? 'new'}
            category={editing}
            categories={categories}
            onClose={() => setEditing(undefined)}
            onSaved={reload}
          />
        </Flex>
      )}
      {deleting && categories && (
        <DeleteModal
          category={deleting}
          hasChildren={categories.some((other) => other.parentId === deleting.id)}
          onClose={() => setDeleting(undefined)}
          onDeleted={async () => {
            // The form must not go on editing a category that is gone.
            setEditing(undefined)
            await reload()
          }}
        />
      )}
    </Stack>
  )
}

/** What a {@link CategoryForm} edits. */
interface CategoryFormProps {
  /** The category to edit, or undefined to create one. */
  category: Category | undefined
  categories: Category[]
  /** Ends editing. */
  onClose: () => void
  /** Reloads the categories. */
  onSaved: () => Promise<void>
}

/**
 * The form that creates or edits a category. It is empty again after creating one.
 *
 * @param props - The category to edit, all categories, and what follows.
 * @returns The form.
 */
function CategoryForm({ category, categories, onClose, onSaved }: CategoryFormProps) {
  const [name, setName] = useState(category?.name ?? '')
  const [icon, setIcon] = useState(category?.icon ?? null)
  const [parentId, setParentId] = useState(category?.parentId ? String(category.parentId) : null)
  const [error, setError] = useState<string>()
  const [busy, setBusy] = useState(false)
  const hasChildren = categories.some((other) => category && other.parentId === category.id)

  /**
   * Saves the category, or shows why that failed.
   *
   * @param event - The form's submit event.
   */
  async function submit(event: FormEvent) {
    event.preventDefault()
    setBusy(true)
    setError(undefined)
    try {
      const body = { name, icon, parentId: parentId ? Number(parentId) : null }
      await (category ? api(`/categories/${category.id}`, 'PUT', body) : api('/categories', 'POST', body))
      await onSaved()
      setName('')
      setIcon(null)
      setParentId(null)
      onClose()
    } catch (e) {
      setError((e as Error).message)
    } finally {
      setBusy(false)
    }
  }

  return (
    <Stack component="form" onSubmit={submit} aria-labelledby="category-form" className="panel" flex="1 1 280px" gap={18}>
      <Title order={2} id="category-form">
        {category ? `${category.name} bearbeiten` : 'Kategorie anlegen'}
      </Title>
      <TextInput
        label="Name"
        placeholder="z. B. Haustier"
        value={name}
        onChange={(event) => setName(event.currentTarget.value)}
        maxLength={100}
        required
        // On narrow screens the form is far below the button that opens it.
        autoFocus={category !== undefined}
      />
      <IconGrid value={icon} onChange={setIcon} />
      <CategorySelect
        label="Übergeordnete Kategorie"
        description={hasChildren && 'Nicht möglich, solange die Kategorie selbst Unterkategorien hat.'}
        placeholder="Keine"
        data={categoryOptions(categories.filter((other) => other.parentId === null && other.id !== category?.id))}
        value={parentId}
        onChange={setParentId}
        disabled={hasChildren}
        clearable
      />
      {error && <Alert color="red">{error}</Alert>}
      <Button type="submit" loading={busy}>
        {category ? 'Änderungen speichern' : 'Kategorie anlegen'}
      </Button>
      {category && (
        <Button variant="subtle" onClick={onClose}>
          Abbrechen
        </Button>
      )}
    </Stack>
  )
}

/** The selection of an {@link IconGrid}. */
interface IconGridProps {
  /** The stored name of the selected icon. Null, or a name that is not offered, selects none. */
  value: string | null
  /** Receives the name of the icon that the user selects. */
  onChange: (name: string) => void
}

/**
 * The icons to choose from, as radio buttons, so that the arrow keys move the selection. The form cannot be submitted
 * without one, unless the category already has an icon that is not offered.
 *
 * @param props - The selected icon, and what happens when another one is selected.
 * @returns The group of radio buttons.
 */
function IconGrid({ value, onChange }: IconGridProps) {
  return (
    <fieldset className="iconGrid">
      <legend className="mantine-InputWrapper-label">Symbol</legend>
      {categoryIconChoices.map(({ name, label }) => (
        <label key={name} title={label}>
          <input
            type="radio"
            name="icon"
            aria-label={label}
            checked={name === value}
            onChange={() => onChange(name)}
            required={value === null}
          />
          <CategoryIcon name={name} size={22} />
        </label>
      ))}
    </fieldset>
  )
}

/** What a {@link DeleteModal} deletes. */
interface DeleteModalProps {
  category: Category
  hasChildren: boolean
  onClose: () => void
  /** Reloads the categories. The dialog closes afterwards. */
  onDeleted: () => Promise<void>
}

/**
 * Asks before deleting a category and names the consequences.
 *
 * @param props - The category and what follows.
 * @returns The dialog.
 */
function DeleteModal({ category, hasChildren, onClose, onDeleted }: DeleteModalProps) {
  const [error, setError] = useState<string>()
  const [busy, setBusy] = useState(false)

  /** Deletes the category, or shows why that failed. */
  async function confirm() {
    setBusy(true)
    setError(undefined)
    try {
      await api(`/categories/${category.id}`, 'DELETE')
      await onDeleted()
      onClose()
    } catch (e) {
      setError((e as Error).message)
      setBusy(false)
    }
  }

  return (
    <Modal opened onClose={onClose} title="Kategorie löschen" closeButtonProps={{ 'aria-label': 'Schließen' }}>
      <Stack>
        <Text>Möchtest du die Kategorie „{category.name}“ löschen?</Text>
        {category.transactionCount > 0 && (
          <Text>Umsätze, die ihre Zuordnung verlieren: {category.transactionCount}</Text>
        )}
        {hasChildren && <Text>Ihre Unterkategorien bleiben erhalten und rücken auf die oberste Ebene.</Text>}
        {error && <Alert color="red">{error}</Alert>}
        <Button color="red" onClick={confirm} loading={busy}>
          Löschen
        </Button>
      </Stack>
    </Modal>
  )
}
