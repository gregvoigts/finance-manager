import { useCallback, useEffect, useState } from 'react'
import { api } from './api'

/** A category as the app lists it. */
export interface Category {
  id: number
  name: string
  /** The stored name of its icon, to be shown with `CategoryIcon`. */
  icon: string
  /** Null at the top level. A parent never has a parent itself. */
  parentId: number | null
  /** Without those of its subcategories. */
  transactionCount: number
}

/**
 * Loads the user's categories, when the component appears and on request.
 *
 * @returns The categories, each parent directly followed by its subcategories, or undefined until they are loaded; the
 * message of the last attempt if it failed; and `reload`, which loads them again and never rejects.
 */
export function useCategories() {
  const [categories, setCategories] = useState<Category[]>()
  const [error, setError] = useState<string>()

  const reload = useCallback(async () => {
    try {
      const all = (await api<Category[]>('/categories')).sort((a, b) => a.name.localeCompare(b.name, 'de'))
      setCategories(
        all
          .filter((category) => category.parentId === null)
          .flatMap((parent) => [parent, ...all.filter((category) => category.parentId === parent.id)]),
      )
      setError(undefined)
    } catch (e) {
      setError((e as Error).message)
    }
  }, [])

  useEffect(() => {
    void reload()
  }, [reload])

  return { categories, error, reload }
}

/** An option of a category menu. */
export interface CategoryOption {
  value: string
  label: string
  /** The stored name of the category's icon, which `CategorySelect` shows before the label. */
  icon: string
}

/**
 * Prepares categories for a menu that assigns one. Subcategories include their parent's name, so that a search for the
 * parent finds them too.
 *
 * @param categories - The categories, in the order of the menu.
 * @returns The options, whose values are the categories' ids.
 */
export const categoryOptions = (categories: Category[]): CategoryOption[] =>
  categories.map(({ id, name, icon, parentId }) => {
    const parent = categories.find((category) => category.id === parentId)
    return { value: String(id), label: parent ? `${parent.name} › ${name}` : name, icon }
  })

/** Follows a parent's id in the value of the option that leaves out its subcategories. */
export const withoutSubcategories = '-only'

/**
 * Prepares categories for a menu that filters by one. Unlike in {@link categoryOptions}, each parent with subcategories
 * is followed by an option for the parent alone.
 *
 * @param categories - All categories, each parent directly followed by its subcategories.
 * @returns The options. Their values are ids, for a parent alone with {@link withoutSubcategories}.
 */
export const categoryFilterOptions = (categories: Category[]) =>
  categoryOptions(categories).flatMap((option) =>
    categories.some((category) => String(category.parentId) === option.value)
      ? [
          option,
          { ...option, value: option.value + withoutSubcategories, label: `${option.label} (ohne Unterkategorie)` },
        ]
      : [option],
  )
