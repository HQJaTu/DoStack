# DoableStack Privacy Policy

**Effective date:** December 20, 2026  
**Last updated:** December 20, 2026

## 1. Introduction

DoableStack is a Windows desktop application designed to help users organise, prioritise, and manage their personal and professional work.

Privacy is an important design principle of DoableStack. The application is designed to keep user data under the user's control, without collecting telemetry, tracking usage, or transmitting information to servers operated by the developer.

This Privacy Policy explains what information DoableStack processes, where that information is stored, and how third-party services may be involved.

**Application developer:** Jari Turkia  
**Privacy contact:** privacy@doablestack.com  
**Website:** https://doablestack.com/privacy

## 2. Information We Collect

DoableStack does not collect personal information for the developer.

Specifically, DoableStack:

- Does not collect usage statistics or analytics.
- Does not track users or their application activity.
- Does not transmit diagnostic information to the developer.
- Does not automatically submit crash reports.
- Does not operate its own backend servers or cloud infrastructure.
- Does not collect information for advertising or marketing purposes.

Information entered into DoableStack, including task descriptions, notes, priorities, and other associated metadata, remains under the user's control.

## 3. Data Storage

DoableStack uses two primary storage locations:

**Application settings**

Application settings are stored locally on the user's Windows computer, under the user's `%LOCALAPPDATA%` directory.

**Task data**

Task information is stored as files in a data folder on the user's computer:

- **Microsoft OneDrive (recommended).** When a signed-in OneDrive is found, DoableStack stores the task data in a folder within it (`Apps\DoableStack`), so the same tasks are available on each of the user's computers. A work or school OneDrive is preferred over a personal one.
- **A local folder.** Without OneDrive, the task data stays on the computer, under the user's `%LOCALAPPDATA%` directory, and is not synchronised anywhere.
- **A folder the user chooses** in the application's settings. That folder is synchronised only if the user picks one that a synchronisation service, such as OneDrive, already covers.

OneDrive is optional, but recommended: it keeps the tasks on every computer the user uses, and provides a copy of the data off the computer.

DoableStack does not upload task information to any infrastructure operated by the developer.

When OneDrive is used, synchronisation is handled through Microsoft's OneDrive service. Microsoft's own privacy policy and service terms apply to the processing and storage of information within OneDrive.

Microsoft Privacy Statement:

https://privacy.microsoft.com/privacystatement

## 4. Third-Party Integrations

DoableStack can provide optional integrations with third-party services.

These integrations are not required for the application's core functionality, apart from the mandatory OneDrive storage and synchronisation.

Users must explicitly enable optional integrations before using them.

### 4.1 Claude Code / Anthropic

DoableStack provides an optional integration with Claude Code through the Model Context Protocol (MCP).

When enabled, Claude Code can access and modify task information stored in DoableStack.

When users interact with Claude Code, information retrieved from DoableStack may be transmitted to Anthropic for processing by its AI services.

Users should be aware that task descriptions, notes, and other information accessed through this integration may become part of the AI conversation context.

Such information is processed according to Anthropic's applicable privacy policy and service terms.

Anthropic Privacy Policy:

https://www.anthropic.com/privacy

### 4.2 Atlassian Jira

DoableStack plans to provide an optional integration with Atlassian Jira.

When this integration becomes available and is enabled by the user, information may be exchanged between DoableStack and Atlassian Jira to provide the integration's functionality.

Information shared with Atlassian will be subject to Atlassian's privacy policy and applicable service terms.

Atlassian Privacy Policy:

https://www.atlassian.com/legal/privacy-policy

The Jira integration is not part of the application's core functionality.

## 5. Clipboard and System Information

**Where a task came from.** When the user opens the new-task window with its keyboard shortcut, DoableStack reads the title of the window the user was working in, and the name of that window's program, for example "msedge: Weekly report - Outlook". This happens only at that moment, and only for that one window. The text is shown in the new-task window as the task's source. If the user creates the task, the source is saved with it in the task data (Section 3), where it helps the user remember what the task was about. If the user cancels, it is discarded. It is never sent to the developer.

Apart from this, DoableStack does not:

- Read or monitor clipboard contents. Text reaches DoableStack only when the user types or pastes it.
- Read the titles or contents of other windows.
- Monitor running applications or processes.
- Collect information about other applications running on the computer.

DoableStack does not perform background monitoring of user activity.

## 6. Network Communications

DoableStack does not operate any network services or communicate with servers operated by the developer.

DoableStack itself makes no network connections. It reads and writes files in its data folder; when that folder is in OneDrive, the OneDrive application synchronises the files.

Optional third-party integrations, such as Claude Code and the planned Atlassian Jira integration, may involve information being exchanged with their respective service providers when those integrations are used.

DoableStack does not independently transmit telemetry, analytics, diagnostic information, or user data to the developer.

## 7. Data Security and Encryption

DoableStack does not implement its own encryption of task data, either at rest or in transit.

Task data stored in OneDrive relies on the security and encryption mechanisms provided by Microsoft OneDrive. Task data stored in a local folder or in a folder the user chooses relies on the security of the user's computer and of that folder.

Users should consult Microsoft's documentation for information about its encryption and security practices.

Application settings stored locally are not independently encrypted by DoableStack.

Users are responsible for ensuring that their Windows accounts, devices, and Microsoft OneDrive accounts are appropriately secured.

## 8. Data Retention and Deletion

DoableStack does not retain user information on developer-operated servers.

Users control their own task data. To delete it, use **Settings → Delete all my data**. After a confirmation, this deletes the task data in the data folder (every task, note and the archive of finished tasks) and the application settings on the computer, and then closes DoableStack. The data can also be deleted by hand, by removing the data folder and the application's folder under `%LOCALAPPDATA%`.

When the user changes the data folder in the settings, DoableStack copies the task data to the new folder and then asks whether the old folder keeps a copy. If the user keeps it, that copy stays where it is until the user deletes it; DoableStack no longer updates it. If the user does not keep it, DoableStack deletes the task data from the old folder after a warning.

When the data folder is in OneDrive, deleting it removes the tasks from all of the user's computers once OneDrive has synchronised the deletion. OneDrive may keep deleted files in its recycle bin for a period that Microsoft sets.

Uninstalling DoableStack removes the application, but not the user's task data or application settings, so that a reinstall or another computer can continue with them. Use **Delete all my data** before uninstalling to remove them.

Once DoableStack is uninstalled, it no longer reads or writes any of the user's information.

## 9. Children's Privacy

DoableStack is suitable for users of all ages.

The application does not knowingly collect personal information from children or other users for the developer.

Users should nevertheless be aware that optional third-party integrations are governed by the respective providers' age requirements and privacy policies.

## 10. Business and Personal Use

DoableStack supports both personal and professional use.

Users are responsible for ensuring that their use of the application complies with any applicable organisational policies, confidentiality requirements, and data protection obligations.

When using DoableStack to manage business information, users should consider whether storing such information in their personal or organisational OneDrive accounts and sharing it with optional third-party integrations is appropriate.

## 11. Third-Party Services and Privacy Policies

DoableStack integrates with or relies on third-party services to provide certain functionality.

These services operate independently of DoableStack and have their own privacy policies, terms of service, data retention practices, and security measures.

The developer of DoableStack does not control how these third-party providers process information.

Users are encouraged to review the applicable privacy policies before enabling or using third-party integrations.

## 12. Changes to This Privacy Policy

This Privacy Policy may be updated when DoableStack gains new functionality, introduces additional integrations, or changes how information is processed.

The latest version will always be published at:

https://doablestack.com/privacy

The revision date at the beginning of this document indicates when the policy was last updated.

Significant changes to the application's data handling practices will be reflected in the updated policy.

## 13. Contact

For questions, concerns, or requests regarding this Privacy Policy, please contact:

**Jari Turkia**

Email: privacy@doablestack.com

Website: https://doablestack.com/privacy