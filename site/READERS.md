# Observe a first visit

[日本語](READERS.ja.md) · [Editorial policy](EDITORIAL.md) · [Run the checks](README.md)

Use this facilitator's sheet to find where a reader gets stuck. Give the participant only one prompt and its starting URL. The second half contains answers.

## Run a short round

1. Recruit .NET developers who have never used StructuralView. For a first pass, try three people per language, one each on A, B and C. Use fresh readers in the next round for D, E or F or to retest a fix. Report observations by task, language and entry point. A single observation can uncover a problem. It cannot establish a success rate.
2. Allow about 15 minutes in a clean browser. Record the site revision and package version first. Prepare a matching console project and SDK for the coding tasks. Record setup problems separately. Use sample data and ask before taking notes. Never publish names, screen recordings or proprietary code.
3. Say “We are testing the guide. Please think aloud and use the site as you normally would.” For A, ask after 30 seconds what they think the library does. For a deep link, start at the target section without a tour. Allow search and backtracking. Record the first action before prompting.
4. Ask for a prediction before the reader runs the example. Let them try a different input, inspect the result and explain what they would change in their own app. If they stop, record where and what they expected before offering a hint. Stop when time is up. Never count a hinted attempt as independent.

## Give one prompt

| ID | Start | Read aloud |
|---|---|---|
| A | [Home](https://immutive.github.io/StructuralView/) | Show current settings and changes to an English and a Japanese reader. What stays the same if the wording changes? |
| B | [Guide index](https://immutive.github.io/StructuralView/docs/) | A fee changed. Keep it in history but omit it from the customer screen. Change the unit price to 75. How many changes should the reviewer see? Is it safe to send the original result? |
| C | [Inside a guide](https://immutive.github.io/StructuralView/docs/selection-parts/#choose-the-columns-to-store) | Rebuild a saved screen from records returned in reverse order. Explain the different counts. What would you keep if a shipment disappeared or a saved key was damaged? |
| D | [Guide index](https://immutive.github.io/StructuralView/docs/) | A supplier owns the model. You cannot edit it. Show how you would follow an item after a reorder and change its label. |
| E | [Inside a guide](https://immutive.github.io/StructuralView/docs/selection/#let-users-choose-fields-at-runtime) | Offer a column before any data arrives. Replace the price with the identifier, reopen the choice and predict the changed values. |
| F | [Guide index](https://immutive.github.io/StructuralView/docs/) | Show the subtotal of an existing quote. Double the quantity, keep the original quote and explain which code can stay unchanged. |

To isolate navigation from comprehension, give a **new person** the same prompt by a different route. For example, repeat B [at the display section](https://immutive.github.io/StructuralView/docs/display/#exclude-a-field-from-comparison-or-hide-it-on-screen). Keep the version, task and time budget fixed.

## Observer's key

- A · One comparison, current values and changes, translated names from resources. The timeout goes from 30 to 60 and the web port from 80 to 443 in either language. Ask where to add another translation.
- B · Two changes, one hidden. Excluding the fee before comparison leaves one. The application must check permissions before sharing the data.
- C · One preset, two requests, four selectors, three values. Request 0 returns 14 and request 1 returns 10 and 20. Distinguish a missing element from a failed restoration. Keep the original settings.
- D · Accept reflection with an explicit matching rule and display override, or an explicit schema. Ask which deployment constraints could influence the choice.
- E · Persist schema and field IDs and key 7. The identifier remains 7 with zero changes. A label or request number alone cannot identify the saved field.
- F · Add a typed calculation once. At price 50, changing quantity from 2 to 4 gives 100 then 200. The original model stays intact.

## Copy one record per attempt

| What to record | Observation |
|---|---|
| Anonymous session ID, date, language, build SHA, package, environment | |
| Task, exact start URL, previous exposure | |
| First interpretation, first click or query, time to relevant section | |
| First obstacle, section URL, expected next step, help given | |
| Prediction, changed input, observed output | |
| Reader's explanation in their own words and what they would reuse | |
| Found the route / completed the task / explained the outcome | Rate each separately |
| Follow-up change, owner, new reader and retest version | |

For each dimension use independent, assisted, unsuccessful or unobserved. Keep observed behavior separate from your interpretation. Record time as supporting context. Flag even a single unsafe disclosure or lost setting. If a reader succeeds after a direct link but fails from the index, investigate navigation. If the direct link also fails, review prerequisites and expected results in the section.

In [#168](https://github.com/Immutive/StructuralView/issues/168), report anonymized findings separately from AI reviews and automated results. Identify untested routes. The [independent coding task](../eng/first-use/task.md) is an optional follow-up for a different reader. A CI run of the reference solution counts only as a software check.
