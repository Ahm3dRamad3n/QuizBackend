# 🧠 Interactive Quiz Platform - Backend API

![C#](https://img.shields.io/badge/C%23-239120?style=for-the-badge&logo=c-sharp&logoColor=white)
![.NET 8](https://img.shields.io/badge/.NET_8-5C2D91?style=for-the-badge&logo=.net&logoColor=white)
![Firebase](https://img.shields.io/badge/Firebase-FFCA28?style=for-the-badge&logo=firebase&logoColor=black)

**[🔴 Live Demo (Frontend)](https://ahm3dramad3n.github.io/Quiz/)** | **[🖥️ Frontend Repository](https://github.com/Ahm3dRamad3n/Quiz)**

## 📌 Elevator Pitch
An enterprise-grade .NET 8 Web API built to power an interactive, highly secure quiz platform. It eliminates manual data entry by allowing users to instantly import AI-generated JSON quizzes. The backend is heavily fortified with cryptographic security (App Check), real-time monitoring, and resilient exception handling.

## 🏗️ Architecture & Folder Structure
The API is built using a clean, layered architectural approach to ensure maintainability and separation of concerns:
- `Controllers/` - API endpoints handling HTTP requests and responses.
- `Services/` - Core business logic and database interactions.
- `DTOs/` - Data Transfer Objects to ensure secure and strictly-typed data flow.
- `Exceptions/` - Custom exception handlers for robust error management.

## ✨ Key Backend Features
- **Intelligent JSON Parsing Engine:** Strictly validates and sanitizes incoming AI-generated JSON quiz schemas before persisting them to Firebase Firestore.
- **Enterprise Exception Handling:** Utilizes .NET 8's `IExceptionHandler` pipeline to gracefully manage errors without crashing the server.
  ```csharp
  builder.Services.AddExceptionHandler<FirestoreExceptionHandler>();
  builder.Services.AddExceptionHandler<ValidationExceptionHandler>();
  builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

  ```

* **Defense in Depth (Security):**
* Custom Middleware intercepts traffic to verify Google-signed Firebase App Check tokens, blocking proxy-rotating attackers instantly.
* Re-validates every input strictly on the backend to prevent client-side manipulation.


* **Proactive Ban System:** A dual-layered ban mechanism (UID for authenticated users, IP for guests) that automatically dispatches **Email Alerts** to administrators upon detecting and blocking malicious activity.

## 🚀 Setup & Installation

1. Clone this repository.
2. **Security Note:** The `.env` file and secret API keys have been explicitly excluded from this repository for security purposes. To run this project locally, you must provide your own Firebase configuration and App Check keys.
3. Configure your local `appsettings.json` or `.env` file with the required Firebase credentials.
4. Run the API using Visual Studio or the .NET CLI:
```bash
dotnet run

```
