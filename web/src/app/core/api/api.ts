import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { firstValueFrom, Observable } from 'rxjs';
import { components } from './schema';

type Schemas = components['schemas'];
export type Unit = Schemas['Unit'];
export type StorageLocation = Schemas['StorageLocation'];
export type FoodCategory = Schemas['FoodCategory'];
export type ConsumptionKind = Schemas['ConsumptionKind'];
export type Receipt = Schemas['ReceiptResponse'];
export type ReceiptLine = Schemas['ReceiptLineResponse'];
export type ReceiptSummary = Schemas['ReceiptSummary'];
export type LineEdit = Partial<Schemas['EditLineRequest']>;
export type Product = Schemas['ProductResponse'];
export type InventoryItem = Schemas['InventoryItemResponse'];
export type InventoryDetail = Schemas['InventoryDetailResponse'];
export type ItemEdit = Partial<Schemas['UpdateItemRequest']>;
export type NewFood = Partial<Schemas['AddFoodRequest']>;
export type Macros = Schemas['MacroTotals'];
export type Recipe = Schemas['RecipeResponse'];
export type RecipeSummary = Schemas['RecipeSummary'];
export type RecipeDraft = Schemas['RecipeDraft'];
export type ConsumeResult = Schemas['ConsumeResult'];

export const LOCATIONS: StorageLocation[] = ['Fridge', 'Freezer', 'Pantry'];

/** What to tell the user when a request fails. */
export function errorText(e: unknown): string {
  const body = e instanceof HttpErrorResponse ? (e.error as { detail?: string; errors?: Record<string, string[]> } | null) : null;
  return body?.detail ?? Object.values(body?.errors ?? {})[0]?.[0] ?? "That didn't work. Check your connection and try again.";
}

@Injectable({ providedIn: 'root' })
export class Api {
  private readonly http = inject(HttpClient);

  receipts = () => this.send<ReceiptSummary[]>(this.http.get<ReceiptSummary[]>('/api/receipts'));
  receipt = (id: string) => this.send(this.http.get<Receipt>(`/api/receipts/${id}`));
  retryReceipt = (id: string) => this.send(this.http.post(`/api/receipts/${id}/retry`, null));
  commitReceipt = (id: string) => this.send(this.http.post(`/api/receipts/${id}/commit`, null));
  editLine = (receiptId: string, lineId: string, edit: LineEdit) =>
    this.send(this.http.put(`/api/receipts/${receiptId}/lines/${lineId}`, edit));
  uploadReceipt(file: File, text: string | null) {
    const form = new FormData();
    form.append('file', file);
    if (text) form.append('text', text);
    return this.send(this.http.post<{ id: string }>('/api/receipts', form));
  }

  /** Our own catalogue. Instant. */
  suggestProducts = (q: string) => this.send(this.http.get<Product[]>('/api/products/search', { params: { q } }));
  /** Also goes online when the catalogue has nothing. */
  searchProducts = (q: string, category: FoodCategory) =>
    this.send(this.http.get<Product[]>('/api/products/search', { params: { q, category, online: true } }));
  productByBarcode = (code: string) => this.send(this.http.get<Product>(`/api/products/barcode/${code}`));
  rateProduct = (id: string, rating: number) => this.send(this.http.put(`/api/products/${id}/rating`, { rating }));

  inventory = () => this.send(this.http.get<InventoryItem[]>('/api/inventory'));
  useSoon = () => this.send(this.http.get<InventoryItem[]>('/api/inventory/use-soon'));
  addFood = (food: NewFood) => this.send(this.http.post('/api/inventory', food));
  undoEaten = (eventId: string) => this.send(this.http.delete(`/api/inventory/eaten/${eventId}`));
  editFood = (itemId: string, food: Partial<Schemas['EditFoodRequest']>) =>
    this.send(this.http.patch(`/api/inventory/${itemId}/food`, food));
  deleteReceipt = (id: string) => this.send(this.http.delete(`/api/receipts/${id}`));
  item = (id: string) => this.send(this.http.get<InventoryDetail>(`/api/inventory/${id}`));
  editItem = (id: string, edit: ItemEdit) => this.send(this.http.patch(`/api/inventory/${id}`, edit));
  consume = (id: string, quantity: number, kind: ConsumptionKind) =>
    this.send(this.http.post<ConsumeResult>(`/api/inventory/${id}/consume`, { quantity, kind }));

  recipes = () => this.send(this.http.get<RecipeSummary[]>('/api/recipes'));
  recipe = (id: string) => this.send(this.http.get<Recipe>(`/api/recipes/${id}`));
  deleteRecipe = (id: string) => this.send(this.http.delete(`/api/recipes/${id}`));
  saveRecipe = (id: string | undefined, recipe: Schemas['RecipeRequest']) =>
    this.send(id ? this.http.put(`/api/recipes/${id}`, recipe) : this.http.post('/api/recipes', recipe));
  readRecipeLink = (url: string) => this.send(this.http.post<RecipeDraft>('/api/recipes/read-link', { url }));
  readRecipeText = (text: string) => this.send(this.http.post<RecipeDraft>('/api/recipes/read-text', { text }));
  readRecipePhoto(file: File) {
    const form = new FormData();
    form.append('file', file);
    return this.send(this.http.post<RecipeDraft>('/api/recipes/read-photo', form));
  }

  private send<T>(request: Observable<T>): Promise<T> {
    return firstValueFrom(request);
  }
}
