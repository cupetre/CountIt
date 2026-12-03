# Food Tracker App — Full Plan

Dec 2, 2026 · @Chupetre

## What it is

A phone-first app that turns grocery receipts into a live inventory of your fridge, freezer and pantry, then tracks what you eat against your gym goals. It is built for one user first: you.

**Goals**

- Know what is at home, when you bought it and when it goes off.
- See the nutrition and quality of everything you buy.
- Hit protein and calorie targets for training without guesswork.
- Waste less food and money, and shop from a plan instead of from memory.
- Get recipes built from what you already have and what your macros still need.

**Not in version 1:** household sharing, store or loyalty-app integrations, ordering groceries, workout tracking.

**Anti-goal:** logging that takes more than about 10 seconds per action. If tracking becomes a chore you will stop, and a stale inventory is worse than none.

## Platform and stack

Build one installable web app (a PWA, or progressive web app) on your own stack. It covers phone and laptop from one codebase, and Capacitor can wrap it as a native app later without a rewrite.

| Layer | Choice | Why |
| --- | --- | --- |
| Frontend | Angular PWA (`@angular/pwa`), mobile-first | Installs to the home screen and opens full-screen; a photo upload opens the camera directly |
| Backend | ASP.NET Core Web API (current .NET LTS) + EF Core | Your main stack |
| Database | PostgreSQL | Relational data with a lot of joins: items, receipts, meals |
| Receipt reading | Claude API with vision | Reads a photo or PDF and returns structured JSON lines |
| Nutrition data | [Open Food Facts](https://world.openfoodfacts.org) + [USDA FoodData Central](https://fdc.nal.usda.gov) | Branded EU products from the first; generic foods (raw chicken, rice, bananas) from the second |
| Images | Azure Blob or S3-compatible storage | Receipt photos, deletable after parsing |
| Notifications | Web Push | Expiry alerts; on iPhone they need the app added to the home screen |
| Hosting | Hetzner VPS or Azure App Service | Cheap and simple for one user |
| Later | Capacitor wrapper | Native barcode scanning, Health Connect or Apple Health, app stores |

## Core features (version 1)

Version 1 is the fridge loop: scan a receipt, see what you have, see what expires, log what you used.

1. **Receipt capture.** Take a photo in the app, upload a PDF or screenshot of a digital receipt, or share one straight into the app from another app (Android supports share targets for PWAs).
2. **Receipt review.** Parsed lines appear as cards. Matched items are pre-filled and unsure ones ask for one tap to confirm, so the app learns each store's abbreviations.
3. **Inventory.** Each item records quantity, unit, store, price, purchase date, location (fridge, freezer or pantry) and whether it is opened.
4. **Expiry tracking.** Shelf life is estimated from category, location and opened state. A date from the label overrides the estimate. A "Use soon" list sorts everything by days left.
5. **Item page.** Shows when you bought it, price, days left, nutrition per 100 g and per pack, Nutri-Score, processing level (NOVA) and your own quality rating.
6. **Consumption logging.** "Ate it", "used some" (with grams or portions), "cooked into a meal" and "threw it out". Free text works too: "had 3 eggs and 200 g chicken".
7. **Waste and spending.** Tracks what got thrown out and what it cost, plus spend per store and per week.
8. **Shopping list.** Built from low stock, your staples and planned meals.

## Gym and nutrition layer

The app sets daily targets from your body and goal, adjusts them for training days, and corrects them every two weeks from your real weight trend.

**Profile:** weight, height, age, sex, activity level, training days per week and goal (cut, maintain or lean bulk).

**Calories:** start from the Mifflin-St Jeor estimate of resting energy (shown here for men; women use −161 instead of +5), multiply by an activity factor of 1.2 to 1.9, then adjust for the goal.

```latex
BMR = 10 \cdot kg + 6.25 \cdot cm - 5 \cdot age + 5
```

| Target | Starting rule | Notes |
| --- | --- | --- |
| Calories, cut | maintenance − 300 to 500 kcal | Aim to lose about 0.5–1% of body weight per week |
| Calories, lean bulk | maintenance + 200 to 300 kcal | Aim to gain about 0.25–0.5% per week |
| Protein | 1.6–2.2 g per kg of body weight | The same every day; the top of the range when cutting |
| Fat | at least about 0.8 g per kg | Keeps hormones and satiety in a good range |
| Carbs | the remaining calories | More on training days, less on rest days |
| Protein per meal | about 25–40 g, 3–5 times a day | The app nudges when a meal is low |

**Auto-adjust:** log your weight daily or every few days. The app compares the 7-day average trend with your goal every 2 weeks and suggests a calorie change of about 100–200 kcal.

**Food quality for the gym:** each product shows protein per 100 kcal and protein per euro alongside Nutri-Score and NOVA. That shows at a glance which foods carry your protein cheaply and leanly.

**Recipes and suggestions:** they use items that expire soonest first and aim at what is left of today's macros, for example "45 g protein and 600 kcal left". You can ask for high-protein, quick, meal-prep or low-calorie versions, and swap in what you have.

**Plan ahead:** a weekly plan for training days and rest days, which feeds the shopping list.

All targets are general sports-nutrition starting points, not medical advice; a doctor or dietitian should set them if you have a health condition.

## How a receipt becomes data

Claude reads the receipt; your one-tap confirmations teach the app each store's abbreviations, so after a few weeks most lines match on their own.

&#91;embedded content: receipt pipeline · 5 steps, 1 decision, 1 learning loop\]

Matching tries your own alias table first, then Open Food Facts, then a generic food. Claude returns strict JSON (store, date, lines with raw text, quantity and price, plus a best-guess product and a confidence score). Only lines below a confidence threshold, about 0.8, ask you to confirm.

## Data model

Twelve tables cover version 1 and the gym layer. Keep products (what something is) separate from inventory items (what you physically have), so one product can be bought many times.

| Table | Key fields |
| --- | --- |
| Product | name, brand, barcode, category, kcal / protein / carbs / fat / fibre / sugar / salt per 100 g, Nutri-Score, NOVA, default shelf life per location |
| ProductAlias | store, raw receipt text, product\_id, confirmed (this is how the app learns abbreviations) |
| Receipt | store, date and time, total, image\_url, parse status |
| ReceiptLine | receipt\_id, raw text, quantity, unit price, line total, matched product\_id, confidence |
| InventoryItem | product\_id, receipt\_line\_id, quantity left, unit, location, opened\_at, expires\_at, expiry source (estimate or label), status |
| ConsumptionEvent | inventory\_item\_id, quantity, type (eaten, cooked, wasted), time, meal\_id |
| Meal | date, meal type, macro totals (a snapshot, so later product edits don't rewrite history) |
| Recipe | title, servings, steps, macros per serving, source (generated or saved) |
| RecipeIngredient | recipe\_id, product\_id, quantity |
| BodyMetric | date, weight, optional waist or body fat |
| Targets | valid from, goal, kcal / protein / carbs / fat for training and rest days |
| ShoppingListItem | product\_id or free text, quantity, reason (low stock, staple, planned meal), done |

Store quantities in grams or millilitres internally and convert for display; it keeps the macro maths simple.

## Screens

The home screen is **Today**: it answers "what's left to eat today, and what must I use first?" in one look.

```
TODAY · Training day
Protein   112 / 170 g   ██████░░░
Calories 1,840 / 2,700
Use soon: chicken breast (1 day) · skyr (2 days) · spinach (2 days)
[ + Log food ]  [ Scan receipt ]  [ Suggest dinner ]
```

1. **Today:** remaining macros, expiring items, quick log, dinner suggestion.
2. **Scan:** camera, upload, or shared file.
3. **Receipt review:** confirm or fix parsed lines, set location (fridge, freezer or pantry).
4. **Inventory:** grouped by fridge, freezer and pantry, sorted by days left, with search and filters.
5. **Item detail:** purchase history, price, expiry, nutrition, quality scores, "freeze it" and "threw it out".
6. **Log:** meals by day, with your usual meals as one-tap templates.
7. **Recipes:** from inventory, filtered by macros, time and effort.
8. **Plan and shopping list:** the week's meals and what to buy.
9. **Progress:** weight trend, how often you hit protein, kcal average, waste in euros, spend per week.
10. **Settings:** profile, goals, training days, staples.

## Roadmap

Ship the fridge loop first and use it on real receipts for two weeks; only then add the gym layer, because nutrition tracking is only as good as the inventory under it.

&#91;embedded content: roadmap · 4 phases, 3 gates\]

Durations are rough estimates for part-time evenings and weekends. Each gate is a check on real use, not on features: if you aren't using the previous phase, fix friction there before building more.

## Advice: what will make this work for you

The app only helps if the data stays fresh, so everything below is about making logging effortless and turning the data into habits.

**In the app design**

- **Log from the inventory, not from a search box.** "Ate it" on an item you already own is one tap. Searching a food database is what kills most trackers.
- **Make your usual meals templates.** Most people eat 10–15 meals on repeat; a "my usual breakfast" button covers most days.
- **Free-text logging.** Type "oats, 2 scoops whey, banana" and let Claude turn it into grams and macros you confirm.
- **A weekly fridge check.** Once a week, swipe through the inventory: still there, half left, gone. Two minutes keeps it accurate.
- **Track protein first.** For the gym it is the target that matters most and the easiest to hit consistently; calories follow.
- **Judge weight by the weekly average.** Daily weight swings 1–2 kg with water and salt; the trend is what counts.

**In your routine**

- **Buy a kitchen scale** (about €10–15). Grams make every macro number real instead of guessed.
- **Snap labels on meat, fish and dairy** when you unpack. That is where expiry estimates are weakest and spoilage costs most.
- **Use the freezer as a pause button.** When the app warns that meat or bread expires tomorrow, freezing it is often better than forcing a meal.
- **A 10-minute Sunday plan.** The app shows what expires this week; pick 3–4 meals around it, batch-cook protein, and the shopping list builds itself.
- **Shop by protein per euro.** After a month of receipts you will see which staples carry your protein cheaply and which are expensive habits.

**For later**

- After 2–3 months you will have real data on spending, waste and how consistently you eat. That is when smarter suggestions become accurate.
- Built cleanly, this doubles as a strong portfolio piece and could be offered to other people as a product.

## Risks, limits and running costs

The biggest risk is not technical: it is the inventory drifting out of date because logging got skipped. Every other risk has a straightforward fix.

| Risk or limit | Mitigation |
| --- | --- |
| Inventory goes stale | One-tap logging, meal templates, weekly fridge check, a "probably gone" status for very old items |
| Abbreviated receipt names | Alias table learns from each confirmation; expect more taps in the first 2–3 weeks |
| Expiry dates are estimates | Label photo overrides; conservative estimates for meat, fish and dairy |
| Loose or deli items have rough nutrition | Map them to generic foods; let you correct them once and remember it |
| Store-brand coverage in Open Food Facts may be patchy | Fall back to generic foods; add your own product entries |
| Receipt images hold card and store details | Private storage, option to delete each image after parsing |
| PWA limits (no Apple Health, weaker barcode scanning) | Capacitor wrapper in phase 4 |

**Running costs (approximate, for one user):** a small Hetzner VPS is about €5 a month. Claude API receipt parsing costs roughly a cent or two per receipt with a mid-tier model; check current API pricing before you build. Open Food Facts and USDA data are free.
