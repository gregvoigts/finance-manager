import { useCallback, useEffect, useState } from 'react'
import { api } from './api'

export interface Category {
  id: number
  name: string
  /** Null at the top level. A parent never has a parent itself. */
  parentId: number | null
  /** Without those of its subcategories. */
  transactionCount: number
}

/** The user's categories, each parent directly followed by its subcategories. */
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

/** Subcategories include their parent's name, so that a search for the parent finds them too. */
export const categoryOptions = (categories: Category[]) =>
  categories.map(({ id, name, parentId }) => {
    const parent = categories.find((category) => category.id === parentId)
    return { value: String(id), label: parent ? `${parent.name} › ${name}` : name }
  })
