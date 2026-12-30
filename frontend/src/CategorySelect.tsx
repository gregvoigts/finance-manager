import { CheckIcon, Select, type SelectProps } from '@mantine/core'
import type { CategoryOption } from './categories'
import { CategoryIcon } from './categoryIcons'

/** What a {@link CategorySelect} offers. All else is as in a Mantine select. */
interface CategorySelectProps extends Omit<SelectProps, 'data' | 'value' | 'leftSection' | 'renderOption'> {
  /** The categories, and possibly options without an icon that stand for something else. */
  data: (CategoryOption | { value: string; label: string })[]
  /** The value of the chosen option, or null for none. */
  value: string | null
}

/**
 * A menu of categories that shows each one's icon before its name, also for the chosen one.
 *
 * @param props - The options, the chosen one, and the other props of a Mantine select.
 * @returns The menu.
 */
export function CategorySelect({ data, value, ...others }: CategorySelectProps) {
  /**
   * Shows the icon of an option.
   *
   * @param optionValue - The option's value, or null for none.
   * @returns The icon, or undefined if there is no such option or it has no icon.
   */
  const renderIcon = (optionValue: string | null) => {
    const option = data.find((other) => other.value === optionValue)
    return option && 'icon' in option ? <CategoryIcon name={option.icon} /> : undefined
  }

  return (
    <Select
      data={data}
      value={value}
      leftSection={renderIcon(value)}
      renderOption={({ option, checked }) => (
        <>
          {checked && <CheckIcon size="0.8em" style={{ flexShrink: 0 }} />}
          {renderIcon(option.value)}
          <span>{option.label}</span>
        </>
      )}
      {...others}
    />
  )
}
