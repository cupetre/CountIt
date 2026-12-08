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
export type MealType = Schemas['MealType'];
export type DaySummary = Schemas['DaySummary'];
export type FoodEntry = Schemas['FoodEntryResponse'];
export type PreviewItem = Schemas['PreviewItem'];
export type LogItem = Partial<Schemas['LogItem']>;
export type Favorite = Schemas['FavoriteResponse'];
export type FavoriteKind = Schemas['FavoriteKind'];
export type Meal = Schemas['MealResponse'];
export type MealIngredient = Schemas['MealIngredient'];
export type MealRequest = Schemas['MealRequest'];
export type MealPlace = Schemas['MealPlaceResponse'];
export type Profile = Schemas['ProfileResponse'];
export type ProfileRequest = Schemas['ProfileRequest'];
export type BodyMetric = Schemas['BodyMetricResponse'];
export type Stats = Schemas['StatsResponse'];
export type Suggestion = Schemas['SuggestionResponse'];
export type Invite = Schemas['InviteResponse'];
export type FeedbackKind = Schemas['FeedbackKind'];
export type FeedbackNote = Schemas['FeedbackResponse'];
export const MEALS: MealType[] = ['Breakfast', 'Lunch', 'Dinner', 'Snack'];

/** A day as the API writes it, in this device's time zone. */
export function isoDate(date = new Date()): string {
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;
}

/** The meal of this hour, the same rule the API uses. */
export function mealNow(date = new Date()): MealType {
  const h = date.getHours();
  return h >= 4 && h < 11 ? 'Breakfast' : h >= 11 && h < 15 ? 'Lunch' : h >= 17 && h < 22 ? 'Dinner' : 'Snack';
}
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

  inventory = () => this.send(this.http.get<InventoryItem[]>('/api/inventory'));
  useSoon = () => this.send(this.http.get<InventoryItem[]>('/api/inventory/use-soon'));
  addFood = (food: NewFood) => this.send(this.http.post('/api/inventory', food));
  removeItem = (itemId: string) => this.send(this.http.delete(`/api/inventory/${itemId}`));
  undoEaten = (eventId: string) => this.send(this.http.delete(`/api/inventory/eaten/${eventId}`));
  editFood = (itemId: string, food: Partial<Schemas['EditFoodRequest']>) =>
    this.send(this.http.patch(`/api/inventory/${itemId}/food`, food));
  deleteReceipt = (id: string) => this.send(this.http.delete(`/api/receipts/${id}`));
  invites = () => this.send(this.http.get<Invite[]>('/api/invites'));
  invite = (email: string) => this.send(this.http.post<Invite>('/api/invites', { email }));
  uninvite = (email: string) => this.send(this.http.delete(`/api/invites/${encodeURIComponent(email)}`));
  sendFeedback = (kind: FeedbackKind, text: string, page: string | null) =>
    this.send(this.http.post('/api/feedback', { kind, text, page }));
  feedback = () => this.send(this.http.get<FeedbackNote[]>('/api/feedback'));
  markFeedback = (id: string, done: boolean) => this.send(this.http.patch(`/api/feedback/${id}`, { done }));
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

  day = (date: string) => this.send(this.http.get<DaySummary>(`/api/days/${date}`));
  markTraining = (date: string, trained: boolean) => this.send(this.http.put(`/api/days/${date}/training`, { trained }));
  /** Calories and protein for that day only. */
  setDayTarget = (date: string, kcal: number, proteinG: number) =>
    this.send(this.http.put(`/api/days/${date}/target`, { kcal, proteinG }));
  resetDayTarget = (date: string) => this.send(this.http.delete(`/api/days/${date}/target`));
  logFood = (date: string, mealType: MealType, items: LogItem[]) =>
    this.send(this.http.post('/api/food-log', { date, mealType, items }));
  previewFood = (text: string) => this.send(this.http.post<PreviewItem[]>('/api/food-log/preview', { text }));
  removeEntry = (id: string) => this.send(this.http.delete(`/api/food-log/${id}`));
  /** A new amount (portions for a whole meal), or another meal of the day. */
  editEntry = (id: string, edit: { quantity?: number; mealType?: MealType }) =>
    this.send(this.http.patch(`/api/food-log/${id}`, edit));

  /** Everyone's meals. Your favorites first, then the ones you have most. */
  /** Search, or browse one place's dishes, or the high-protein ones. */
  meals = (q = '', filter: { place?: string; highProtein?: boolean } = {}) =>
    this.send(this.http.get<Meal[]>('/api/meals', {
      params: { ...(q ? { q } : {}), ...(filter.place ? { place: filter.place } : {}), ...(filter.highProtein ? { highProtein: true } : {}) },
    }));
  mealPlaces = () => this.send(this.http.get<MealPlace[]>('/api/meals/places'));
  meal = (id: string) => this.send(this.http.get<Meal>(`/api/meals/${id}`));
  saveMeal = (id: string | undefined, meal: MealRequest) =>
    id ? this.send(this.http.put(`/api/meals/${id}`, meal)).then(() => this.meal(id))
      : this.send(this.http.post<Meal>('/api/meals', meal));
  deleteMeal = (id: string) => this.send(this.http.delete(`/api/meals/${id}`));
  logMeal = (id: string, date: string, mealType: MealType, portions = 1) =>
    this.send(this.http.post(`/api/meals/${id}/log`, { date, mealType, portions }));
  favoriteMeal = (id: string) => this.send(this.http.post(`/api/meals/${id}/favorite`, null));
  unfavoriteMeal = (id: string) => this.send(this.http.delete(`/api/meals/${id}/favorite`));
  /** What you logged at that meal becomes a shared meal, and one of your favorites. */
  mealFromDay = (name: string, date: string, mealType: MealType) =>
    this.send(this.http.post<Meal>('/api/meals/from-day', { name, date, mealType }));
  favorites = () => this.send(this.http.get<Favorite[]>('/api/favorites'));
  /** What you ate at that meal, kept as one favorite. */
  saveMealFavorite = (name: string, date: string, mealType: MealType) =>
    this.send(this.http.post('/api/favorites/meal', { name, date, mealType }));
  /** A food from your log with the amount you had, or a food with your usual amount. */
  saveFoodFavorite = (food: { entryId: string } | { productId: string; quantity: number; unit: Unit }) =>
    this.send(this.http.post<Favorite>('/api/favorites/food', food));
  logFavorite = (id: string, date: string, mealType: MealType) =>
    this.send(this.http.post(`/api/favorites/${id}/log`, null, { params: { date, mealType } }));
  removeFavorite = (id: string) => this.send(this.http.delete(`/api/favorites/${id}`));
  profile = () => this.send(this.http.get<Profile>('/api/profile'));
  saveProfile = (profile: ProfileRequest) => this.send(this.http.put('/api/profile', profile));
  weigh = (date: string, weightKg: number) => this.send(this.http.post('/api/body-metrics', { date, weightKg }));
  weights = (from: string, to: string) => this.send(this.http.get<BodyMetric[]>('/api/body-metrics', { params: { from, to } }));
  suggestion = () => this.send(this.http.get<Suggestion | null>('/api/targets/suggestion'));
  acceptSuggestion = () => this.send(this.http.post('/api/targets/suggestion/accept', null));
  stats = (from: string, to: string) => this.send(this.http.get<Stats>('/api/stats', { params: { from, to } }));

  private send<T>(request: Observable<T>): Promise<T> {
    return firstValueFrom(request);
  }
}
