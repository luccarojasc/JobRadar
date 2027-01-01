import { expect, test } from 'vitest'
import { weightsFor } from './Profile'

test('allows an empty profile or a full allocation', () => {
  expect(weightsFor([])).toEqual({})
  expect(weightsFor([{ name: ' A ', weight: 30 }, { name: 'B', weight: 70 }])).toEqual({ A: 30, B: 70 })
})

test('rejects duplicate or missing names and incomplete allocations', () => {
  expect(weightsFor([{ name: 'A', weight: 50 }, { name: ' A ', weight: 50 }])).toBeNull()
  expect(weightsFor([{ name: ' ', weight: 100 }])).toBeNull()
  expect(weightsFor([{ name: 'A', weight: 90 }])).toBeNull()
})
