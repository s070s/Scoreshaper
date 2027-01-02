# Areas to decide

One row per area. Take only the rows the project needs. "Start with" is where the comparison begins, not the answer; the requirements decide. No product is named here because versions, prices and licences change: look them up (step 4 of the skill).

| Area | Start with | Ask | More than that only when |
|---|---|---|---|
| Programming language | the one the team knows and the platform supports best | Does it run where the users are? Are the needed libraries maintained? | a requirement (speed, device, library) fails with it, shown by a test or its documentation |
| Framework | the usual one of that language with long support | Does it bring sign-in, data access, tests and jobs along? | a named need is missing in it |
| Backend architecture | from `DESIGN.md`: one program with modules | Does the framework support that shape without extra parts? | `DESIGN.md` holds a decision record for services |
| Frontend | pages rendered by the server, little script | Is it a form and list site, or an application with much state on the screen? Offline use? Search engines? | the screens hold much shared state, or must work offline |
| Database and storage | one relational database; a single-file one for one machine; plain files for media | How is the data read? What must change together? How much in the last year of the project? | a row of skill system-design, `references/decisions.md`, says so |
| Data access | the framework's own mapper, plain SQL for the few heavy queries | Does it support the database version, migrations and parameters? | a measured query cannot be written well with it |
| Messaging and background work | a scheduled job or a jobs table in the database | How long may it take? May it be lost? What if it runs twice? | the design's queue decision names the number |
| Caching | none, then a cache inside the process | Which measured read is too slow? How old may the data be? | a row of skill system-design, `references/decisions.md`, says so |
| Sign-in and permissions | the framework's own accounts, or the organisation's existing provider | Who may do what? Is there a provider already? Second factor? | customers need their own provider, by a standard protocol |
| Hosting and cloud | one managed host or server in the needed region | Who updates it at night? What does it cost at the peak? How does the data get out? | the allowed downtime or the peak load needs more than one machine |
| CI/CD and delivery | checks on the developer's machine and one repeatable release script | How often is it released? What is the way back? | the workflow line says `ci=github-actions`, or several people release |
| Monitoring and logging | structured logs, an error report, one health check | Who gets the alarm, and what do they do then? | several programs take part in one request |
| Test frameworks | the usual one of the language, one browser tool when there are screens | Does it run without network and in a fixed time zone? | a requirement needs it, such as load or accessibility tests |

For each choice also write how you would leave it: the export format of the data, the standard behind the interface, and the part of the code that knows the product.
