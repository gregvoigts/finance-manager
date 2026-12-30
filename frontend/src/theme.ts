import { Alert, Anchor, Badge, Checkbox, colorsTuple, createTheme, defaultVariantColorsResolver, Table, type CSSVariablesResolver } from '@mantine/core'

/** The colours of one colour scheme. */
interface Palette {
  /** Behind the navigation. */
  page: string
  /** Behind the content. */
  surface: string
  /** Panels, hovered rows and neutral badges. */
  sunken: string
  ink: string
  muted: string
  /** Separates rows and sections. */
  line: string
  /** Outlines controls. */
  edge: string
  accent: string
  onAccent: string
  accentSoft: string
  income: string
  expense: string
  onExpense: string
  warningBackground: string
  warningInk: string
  danger: string
  successBackground: string
  successInk: string
}

const light: Palette = {
  page: '#EDF2F3',
  surface: '#FFFFFF',
  sunken: '#F4F7F8',
  ink: '#14242C',
  muted: '#51646E',
  line: '#DAE3E6',
  edge: '#8399A3',
  accent: '#0A6480',
  onAccent: '#FFFFFF',
  accentSoft: '#D9EBF1',
  income: '#1583A8',
  expense: '#E08426',
  onExpense: '#2B1602',
  warningBackground: '#FCEBD5',
  warningInk: '#874705',
  danger: '#B3261E',
  successBackground: '#DDF0E6',
  successInk: '#1B5E3C',
}

const dark: Palette = {
  page: '#111B20',
  surface: '#19262D',
  sunken: '#202F37',
  ink: '#E7EFF2',
  muted: '#A0B3BC',
  line: '#2C3D46',
  edge: '#6F8792',
  accent: '#6CC3DF',
  onAccent: '#06222C',
  accentSoft: '#1E3F4C',
  income: '#3A9DC0',
  expense: '#D07B26',
  onExpense: '#1E0F01',
  warningBackground: '#432E15',
  warningInk: '#F5C185',
  danger: '#FF9C92',
  successBackground: '#1B3D2C',
  successInk: '#9ADDB8',
}

export const theme = createTheme({
  fontFamily: "'Hanken Grotesk Variable', system-ui, sans-serif",
  fontSizes: { xs: '0.875rem', sm: '0.9375rem', md: '0.9375rem' },
  lineHeights: { xs: '1.45', sm: '1.45', md: '1.45' },
  headings: {
    textWrap: 'balance',
    sizes: {
      h1: { fontSize: '1.875rem', lineHeight: '2.75rem', fontWeight: '700' },
      h2: { fontSize: '1.1875rem', lineHeight: '1.3', fontWeight: '650' },
      h3: { fontSize: '1rem', lineHeight: '1.35', fontWeight: '650' },
    },
  },
  defaultRadius: 10,
  primaryColor: 'petrol',
  white: light.surface,
  black: light.ink,
  colors: {
    petrol: colorsTuple(light.accent),
    // Mantine's own styles take the borders and backgrounds of inputs, menus and tables from these shades.
    gray: [
      light.sunken,
      light.sunken,
      light.line,
      light.line,
      light.edge,
      light.muted,
      light.muted,
      light.muted,
      light.ink,
      light.ink,
    ],
    dark: [
      dark.ink,
      dark.ink,
      dark.muted,
      dark.muted,
      dark.edge,
      dark.sunken,
      dark.surface,
      dark.surface,
      dark.page,
      dark.page,
    ],
  },
  // The dark accent is a light colour, on which Mantine's white text would be unreadable.
  variantColorResolver: (input) => ({
    ...defaultVariantColorsResolver(input),
    ...(input.variant === 'filled' && { color: 'var(--on-accent)' }),
  }),
  components: {
    Alert: Alert.extend({ defaultProps: { radius: 14 } }),
    Anchor: Anchor.extend({ defaultProps: { underline: 'always' } }),
    Badge: Badge.extend({ defaultProps: { variant: 'light', color: 'gray', size: 'lg', radius: 6 } }),
    Checkbox: Checkbox.extend({ defaultProps: { radius: 4, iconColor: 'var(--on-accent)' } }),
    Table: Table.extend({
      defaultProps: { highlightOnHover: true, highlightOnHoverColor: 'var(--sunken)', borderColor: 'var(--line)' },
    }),
  },
})

/**
 * Provides a palette to the app's own styles and to Mantine's components.
 *
 * @param palette - The colours of the scheme.
 * @returns The CSS variables by name.
 */
const toVariables = (palette: Palette) => ({
  '--page': palette.page,
  '--sunken': palette.sunken,
  '--line': palette.line,
  '--edge': palette.edge,
  '--on-accent': palette.onAccent,
  '--accent-soft': palette.accentSoft,
  '--income': palette.income,
  '--expense': palette.expense,
  '--on-expense': palette.onExpense,
  '--mantine-color-body': palette.surface,
  '--mantine-color-text': palette.ink,
  '--mantine-color-dimmed': palette.muted,
  '--mantine-color-placeholder': palette.muted,
  '--mantine-color-anchor': palette.accent,
  '--mantine-color-error': palette.danger,
  '--mantine-color-default': 'transparent',
  '--mantine-color-default-hover': palette.sunken,
  '--mantine-color-default-color': palette.ink,
  '--mantine-color-default-border': palette.edge,
  '--mantine-color-petrol-filled': palette.accent,
  '--mantine-color-petrol-filled-hover': `color-mix(in srgb, ${palette.accent} 88%, white)`,
  '--mantine-color-petrol-light': palette.accentSoft,
  '--mantine-color-petrol-light-hover': palette.accentSoft,
  '--mantine-color-petrol-light-color': palette.accent,
  '--mantine-color-red-filled': palette.danger,
  '--mantine-color-red-filled-hover': `color-mix(in srgb, ${palette.danger} 88%, white)`,
  '--mantine-color-red-light-hover': palette.sunken,
  '--mantine-color-red-light-color': palette.danger,
  '--mantine-color-gray-light': palette.sunken,
  '--mantine-color-gray-light-color': palette.muted,
  '--mantine-color-orange-light': palette.warningBackground,
  '--mantine-color-orange-light-color': palette.warningInk,
  '--mantine-color-green-light': palette.successBackground,
  '--mantine-color-green-light-color': palette.successInk,
})

/**
 * Applies the palettes to both colour schemes.
 *
 * @returns The CSS variables of each scheme.
 */
export const cssVariablesResolver: CSSVariablesResolver = () => ({
  variables: {},
  light: toVariables(light),
  dark: toVariables(dark),
})
