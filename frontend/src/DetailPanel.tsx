import { ActionIcon, Alert, Button, CloseButton, Group, Loader, Stack, Tabs, Text, Title } from '@mantine/core'
import { useId, useState, type MouseEvent, type ReactNode, type Ref } from 'react'
import { formatDate, formatIban, formatMoney, formatSignedMoney } from './accounts'
import { useApi } from './api'
import type { CategoryOption } from './categories'
import { CategorySelect } from './CategorySelect'
import type { AssignCategory, EntryDetails, EntrySide } from './transactions'

/** What a {@link DetailPanel} shows and how it reports back. */
interface DetailPanelProps {
  /** The number of the open entry. */
  id: number
  /** Change it to load the entry again. */
  version: number
  /** The categories to choose from. */
  options: CategoryOption[]
  /** The ids of the accounts that the list is filtered by, as in the address. Empty for all accounts. */
  accountIds: string[]
  /** Where the entry is in the list. Undefined if that is not known. */
  position: string | undefined
  /** Opens the entry before this one. Undefined if there is none. */
  onPrevious: (() => void) | undefined
  /** Opens the entry after this one. Undefined if there is none. */
  onNext: (() => void) | undefined
  onAssign: AssignCategory
  onClose: () => void
  /** The panel's element, which can be focused. */
  ref: Ref<HTMLElement>
}

/**
 * Shows everything known about one entry of the list, beside the list or, on narrow screens, over it. Takes the focus
 * when it appears. Its button and Escape close it, and its arrows step through the list.
 *
 * @param props - The entry, its position, the possible categories, the filtered accounts and what to do when the user
 * chooses a category, steps to another entry or closes the panel.
 * @returns The panel, with a message instead of the details if the entry does not exist.
 */
export function DetailPanel({
  id,
  version,
  options,
  accountIds,
  position,
  onPrevious,
  onNext,
  onAssign,
  onClose,
  ref,
}: DetailPanelProps) {
  const { data, error } = useApi<EntryDetails>(`/transactions/${id}`, version)
  // Until the answer arrives, the data is that of the entry that was open before.
  const details = data?.id === id ? data : undefined
  // Kept here, because the content is replaced when the user steps to another entry.
  const [originalShown, setOriginalShown] = useState(false)

  return (
    <aside
      ref={ref}
      className="detail"
      aria-label="Details"
      tabIndex={-1}
      onKeyDown={(event) => {
        // In an open menu, Escape closes only the menu.
        if (event.key === 'Escape' && !(event.target as Element).matches('[aria-haspopup][aria-expanded=true]')) {
          onClose()
        }
      }}
    >
      <Stack className="detailContent" gap={28} p="36px 32px 48px">
        <Group justify="space-between" gap={12} wrap="nowrap">
          <Group gap={4} wrap="nowrap">
            <StepButton label="Vorheriger Umsatz" path="M4 11.5 9 6.5l5 5" onStep={onPrevious} />
            <StepButton label="Nächster Umsatz" path="M4 6.5l5 5 5-5" onStep={onNext} />
            <Text c="dimmed" pl={8} role="status">
              {position}
            </Text>
          </Group>
          <CloseButton size={44} iconSize={22} aria-label="Details schließen" onClick={onClose} autoFocus />
        </Group>
        {error ? (
          <Alert color="red">{error}</Alert>
        ) : !details ? (
          <Loader aria-label="Wird geladen" />
        ) : (
          <>
            {details.sides.length > 1 ? (
              <TransferDetails sides={details.sides} accountIds={accountIds} />
            ) : (
              <TransactionDetails
                details={details}
                options={options}
                onAssign={onAssign}
                originalShown={originalShown}
                onOriginalShownChange={setOriginalShown}
              />
            )}
            <Text size="xs" c="dimmed">
              Interne Umsatznummer {details.id}
            </Text>
          </>
        )}
      </Stack>
    </aside>
  )
}

/** The content of a {@link StepButton}. */
interface StepButtonProps {
  label: string
  /** The arrow, drawn in a square of 18 by 18. */
  path: string
  /** Opens the other entry. Undefined disables the button. */
  onStep: (() => void) | undefined
}

/**
 * An arrow that opens another entry of the list. It keeps the focus when it becomes disabled at the end of the list, so
 * that the panel still reacts to Escape.
 *
 * @param props - The arrow, its name and what it does.
 * @returns The button.
 */
function StepButton({ label, path, onStep }: StepButtonProps) {
  return (
    <ActionIcon
      variant="subtle"
      color="gray"
      size={44}
      aria-label={label}
      aria-disabled={!onStep}
      style={onStep ? undefined : { background: 'none', cursor: 'default', opacity: 0.35 }}
      onClick={onStep}
    >
      <svg
        width="18"
        height="18"
        viewBox="0 0 18 18"
        fill="none"
        stroke="currentColor"
        strokeWidth="1.8"
        strokeLinecap="round"
        strokeLinejoin="round"
        aria-hidden="true"
      >
        <path d={path} />
      </svg>
    </ActionIcon>
  )
}

/** The content of a {@link CategorySection}. */
interface CategorySectionProps {
  /** A transaction, so it has exactly one side. */
  details: EntryDetails
  /** The categories to choose from. */
  options: CategoryOption[]
  onAssign: AssignCategory
}

/** The content of {@link TransactionDetails}. */
interface TransactionDetailsProps extends CategorySectionProps {
  /** Whether the user wants to see the original row. */
  originalShown: boolean
  /** Shows or hides the original row. */
  onOriginalShownChange: (shown: boolean) => void
}

/**
 * The parts of the panel that describe a transaction.
 *
 * @param props - The transaction, the possible categories, how to save one, and whether its original row is shown.
 * @returns The heading, category, booking, counterparty and original row.
 */
function TransactionDetails({
  details,
  options,
  onAssign,
  originalShown,
  onOriginalShownChange,
}: TransactionDetailsProps) {
  const [side] = details.sides

  return (
    <>
      <Stack gap={6}>
        <Title order={2} style={{ overflowWrap: 'anywhere' }}>
          {side.counterparty}
        </Title>
        <Text fz={36} lh={1.15} fw={700} lts="-0.025em">
          {formatSignedMoney(side.amount)}
        </Text>
        <Text c="dimmed">
          {side.accountName}, {formatDate(side.bookingDate)}
        </Text>
        {side.pending && <PendingNote />}
      </Stack>
      <CategorySection details={details} options={options} onAssign={onAssign} />
      <Facts title="Buchung">
        <Fact name="Konto">{side.accountName}</Fact>
        <Fact name="Status">{statusOf(side)}</Fact>
        <Fact name="Buchungsdatum">{formatDate(side.bookingDate)}</Fact>
        <Fact name="Wertstellung">{formatDate(side.valueDate)}</Fact>
      </Facts>
      <Facts title="Gegenüber">
        <Fact name="Name">{side.counterparty}</Fact>
        <Fact name="IBAN">
          {side.counterpartyIban ? (
            <CopyableIban iban={side.counterpartyIban} />
          ) : (
            <Text span c="dimmed">
              Von der Bank nicht angegeben
            </Text>
          )}
        </Fact>
        <Fact name="Verwendungszweck">{side.purpose}</Fact>
      </Facts>
      <OriginalSection side={side} shown={originalShown} onShownChange={onOriginalShownChange} />
    </>
  )
}

/**
 * The parts of the panel that describe a transfer.
 *
 * @param props - Both sides, the sender first, and the ids of the accounts that the list is filtered by.
 * @returns The heading, booking, both accounts and the original rows.
 */
function TransferDetails({ sides, accountIds }: { sides: EntrySide[]; accountIds: string[] }) {
  const [sender, recipient] = sides

  return (
    <>
      <Stack gap={6}>
        <Title order={2}>Umbuchung</Title>
        <Text fz={36} lh={1.15} fw={700} lts="-0.025em">
          {formatMoney(Math.abs(sender.amount))}
        </Text>
        <Text c="dimmed" style={{ overflowWrap: 'anywhere' }}>
          Von {sender.accountName} an {recipient.accountName}
        </Text>
        {sides.some((side) => side.pending) && <PendingNote />}
      </Stack>
      <Text className="detailBox">Umbuchungen haben keine Kategorie und zählen nicht im Monatsbericht.</Text>
      <Facts title="Buchung">
        <Fact name="Status">{onceOrPerAccount(sides, statusOf)}</Fact>
        <Fact name="Verwendungszweck">{onceOrPerAccount(sides, (side) => side.purpose)}</Fact>
      </Facts>
      <AccountFacts title="Sender" side={sender} />
      <AccountFacts title="Empfänger" side={recipient} />
      <TransferOriginalSection sides={sides} accountIds={accountIds} />
    </>
  )
}

/**
 * Shows one account of a transfer with all its IBANs and when the money moved there.
 *
 * @param props - The account's role in the transfer and its side.
 * @returns The section.
 */
function AccountFacts({ title, side }: { title: string; side: EntrySide }) {
  return (
    <Facts title={title}>
      <Fact name="Konto">{side.accountName}</Fact>
      <Fact name="IBAN">
        {side.accountIbans.map((iban) => (
          <CopyableIban key={iban} iban={iban} label={`IBAN ${formatIban(iban)} von ${side.accountName} kopieren`} />
        ))}
        {side.accountIbans.length === 0 && (
          <Text span c="dimmed">
            Nicht hinterlegt
          </Text>
        )}
      </Fact>
      <Fact name="Buchungsdatum">{formatDate(side.bookingDate)}</Fact>
      <Fact name="Wertstellung">{formatDate(side.valueDate)}</Fact>
    </Facts>
  )
}

/**
 * Explains why the balance does not include a pending entry yet.
 *
 * @returns The explanation.
 */
function PendingNote() {
  return (
    <Text mt={8}>
      <strong>Vorgemerkt.</strong> Die Bank hat den Umsatz angekündigt, aber noch nicht gebucht. Im Kontostand fehlt er
      noch.
    </Text>
  )
}

/**
 * Names the status of a side.
 *
 * @param side - The side.
 * @returns "Vorgemerkt" or "Gebucht".
 */
const statusOf = (side: EntrySide) => (side.pending ? 'Vorgemerkt' : 'Gebucht')

/**
 * Describes something that the sides of a transfer may have in common.
 *
 * @param sides - Both sides.
 * @param describe - Returns the text of one side.
 * @returns The text if both sides have the same, otherwise a line with the account's name for each side.
 */
function onceOrPerAccount(sides: EntrySide[], describe: (side: EntrySide) => string) {
  const [first, second] = sides.map(describe)
  return first === second ? first : sides.map((side) => `${side.accountName}: ${describe(side)}`).join('\n')
}

/**
 * Shows a transaction's category and who assigned it. A new choice is saved immediately.
 *
 * @param props - The transaction, the possible categories and how to save one.
 * @returns The category menu and, if the AI is uncertain, a button that confirms its choice.
 */
function CategorySection({ details, options, onAssign }: CategorySectionProps) {
  const { id, categoryId, categorizedBy, confidence, uncertain } = details
  const headingId = useId()
  const [busy, setBusy] = useState(false)
  const [failed, setFailed] = useState(false)

  /**
   * Saves a category as the user's own choice.
   *
   * @param chosen - The category's id, or null for none.
   */
  async function save(chosen: number | null) {
    setBusy(true)
    setFailed(!(await onAssign([id], chosen)))
    setBusy(false)
  }

  /**
   * Confirms the AI's choice. The button then disappears, so the panel takes the focus and still reacts to Escape.
   *
   * @param event - The click on the button.
   */
  function confirm(event: MouseEvent<HTMLButtonElement>) {
    event.currentTarget.closest('aside')?.focus()
    void save(categoryId)
  }

  return (
    <section aria-labelledby={headingId} className={uncertain ? 'detailBox uncertain' : 'detailBox'}>
      <Title order={3} id={headingId}>
        Kategorie
      </Title>
      <Group gap={8}>
        <CategorySelect
          aria-labelledby={headingId}
          flex="1 1 200px"
          placeholder="Ohne Kategorie"
          nothingFoundMessage="Keine Kategorie gefunden"
          data={options}
          value={categoryId === null ? null : String(categoryId)}
          onChange={(value) => save(value === null ? null : Number(value))}
          // Unlike a disabled menu, it keeps the focus.
          readOnly={busy}
          searchable
          clearable
        />
        {uncertain && (
          <Button onClick={confirm} disabled={busy}>
            Passt
          </Button>
        )}
      </Group>
      <Text c="inherit">
        {categoryId === null
          ? 'Weder du noch die KI haben eine Kategorie zugeordnet.'
          : categorizedBy === 'User'
            ? 'Von dir zugeordnet.'
            : `Von der KI zugeordnet${confidence === null ? '' : `, zu ${confidence} % sicher`}.`}
        {uncertain && ' Bestätige die Kategorie oder wähle eine andere.'}
      </Text>
      {failed && (
        <Text role="alert" c="var(--mantine-color-error)">
          Die Kategorie konnte nicht gespeichert werden.
        </Text>
      )}
    </section>
  )
}

/** The content of an {@link OriginalSection}. */
interface OriginalSectionProps {
  side: EntrySide
  /** Whether the row is shown, provided that a statement contains the side. */
  shown: boolean
  /** Shows or hides the row. */
  onShownChange: (shown: boolean) => void
}

/**
 * Shows the statement row of a side once the user asks for it.
 *
 * @param props - The side, whether its row is shown and how to change that.
 * @returns The section, which only says so if no statement contains the side.
 */
function OriginalSection({ side, shown, onShownChange }: OriginalSectionProps) {
  const headingId = useId()

  return (
    <Stack component="section" aria-labelledby={headingId} gap={8} pt={16} style={{ borderTop: '1px solid var(--line)' }}>
      <Group justify="space-between" gap={12} mih={44} wrap="nowrap">
        <Title order={3} id={headingId}>
          Originalzeile aus dem Kontoauszug
        </Title>
        {side.original && (
          <Button variant="subtle" aria-expanded={shown} onClick={() => onShownChange(!shown)}>
            {shown ? 'Ausblenden' : 'Anzeigen'}
          </Button>
        )}
      </Group>
      {!side.original && (
        <Text c="dimmed">Noch kein Kontoauszug von {side.accountName} enthält diesen Umsatz.</Text>
      )}
      {side.original && shown && <OriginalRow cells={side.original} />}
    </Stack>
  )
}

/**
 * Shows the statement rows of a transfer, one tab for each account whose statement contains it. Until the user picks a
 * tab, it shows the only account that the list is filtered by or, without a row of that one, the first.
 *
 * @param props - Both sides, the sender first, and the ids of the accounts that the list is filtered by.
 * @returns The section, which also names an account whose statement is missing.
 */
function TransferOriginalSection({ sides, accountIds }: { sides: EntrySide[]; accountIds: string[] }) {
  const headingId = useId()
  // Null until the user picks a tab.
  const [picked, setPicked] = useState<string | null>(null)
  const known = sides.filter((side) => side.original)
  const filtered = sides.filter((side) => accountIds.includes(String(side.accountId)))
  const preselected = filtered.length === 1 && filtered[0].original ? filtered[0] : known[0]

  /**
   * Identifies a side by its position, because two accounts can have the same name.
   *
   * @param side - One of the sides.
   * @returns The value of its tab.
   */
  const tabOf = (side: EntrySide) => String(sides.indexOf(side))

  return (
    <Stack component="section" aria-labelledby={headingId} gap={12} pt={24} style={{ borderTop: '1px solid var(--line)' }}>
      <Title order={3} id={headingId}>
        {known.length > 1 ? 'Originalzeilen aus den Kontoauszügen' : 'Originalzeile aus dem Kontoauszug'}
      </Title>
      {known.length > 0 && (
        <Tabs value={picked ?? tabOf(preselected)} onChange={setPicked}>
          <Tabs.List aria-labelledby={headingId}>
            {known.map((side) => (
              <Tabs.Tab key={tabOf(side)} value={tabOf(side)}>
                {side.accountName}
              </Tabs.Tab>
            ))}
          </Tabs.List>
          {known.map((side) => (
            <Tabs.Panel key={tabOf(side)} value={tabOf(side)}>
              <OriginalRow cells={side.original!} />
            </Tabs.Panel>
          ))}
        </Tabs>
      )}
      {sides
        .filter((side) => !side.original)
        .map((side) => (
          <Text key={tabOf(side)} c="dimmed">
            Noch kein Kontoauszug von {side.accountName} enthält diese Umbuchung.
          </Text>
        ))}
    </Stack>
  )
}

/**
 * Lists the columns of a statement row. They are numbered, because their names are not stored.
 *
 * @param props - The text of each column.
 * @returns The columns, with "leer" for those without text.
 */
function OriginalRow({ cells }: { cells: string[] }) {
  return (
    <dl className="facts original">
      {cells.map((cell, index) => (
        // The number identifies a column.
        // oxlint-disable-next-line react/no-array-index-key
        <Fact key={index} name={`Spalte ${index + 1}`}>
          {cell || (
            <Text span inherit c="dimmed">
              leer
            </Text>
          )}
        </Fact>
      ))}
    </dl>
  )
}

/**
 * A section of names and values.
 *
 * @param props - The heading and one {@link Fact} for each line.
 * @returns The section.
 */
function Facts({ title, children }: { title: string; children: ReactNode }) {
  const headingId = useId()

  return (
    <Stack component="section" aria-labelledby={headingId} gap={4}>
      <Title order={3} id={headingId}>
        {title}
      </Title>
      <dl className="facts">{children}</dl>
    </Stack>
  )
}

/**
 * One line of a list of facts.
 *
 * @param props - The name and, as children, the value.
 * @returns The line.
 */
function Fact({ name, children }: { name: string; children: ReactNode }) {
  return (
    <div>
      <dt>{name}</dt>
      <dd>{children}</dd>
    </div>
  )
}

/**
 * Shows an IBAN with a button that copies it without spaces.
 *
 * @param props - The IBAN without spaces and the button's accessible name, which tells several IBANs apart.
 * @returns The IBAN, the button and, after a click, whether copying worked.
 */
function CopyableIban({ iban, label = 'IBAN kopieren' }: { iban: string; label?: string }) {
  const [copied, setCopied] = useState<boolean>()

  /**
   * Copies the IBAN and keeps the focus on the button.
   *
   * @param event - The click on the button.
   */
  function copy(event: MouseEvent<HTMLButtonElement>) {
    setCopied(copyText(iban))
    event.currentTarget.focus()
  }

  return (
    <Group gap="0 12px">
      <span>{formatIban(iban)}</span>
      <Button variant="subtle" px={0} my={-11} aria-label={label} onClick={copy}>
        Kopieren
      </Button>
      {/* Always rendered, because screen readers announce only changes of an existing status. */}
      <Text span c="dimmed" role="status">
        {copied !== undefined && (copied ? 'Kopiert' : 'Kopieren nicht möglich')}
      </Text>
    </Group>
  )
}

/**
 * Copies a text to the clipboard. Moves the focus. Uses the old browser command, because the app is served over plain
 * HTTP, where browsers do not offer `navigator.clipboard`.
 *
 * @param text - The text to copy.
 * @returns Whether the browser copied it.
 */
function copyText(text: string) {
  const field = document.createElement('textarea')
  field.value = text
  field.style.position = 'fixed'
  document.body.append(field)
  field.select()
  const copied = document.execCommand('copy')
  field.remove()
  return copied
}
