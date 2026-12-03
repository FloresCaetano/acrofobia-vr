# Arquitectura

## Vista general

```mermaid
flowchart LR
    subgraph PC_Paciente["App Unity (paciente)"]
        Boot["Escena Boot (persistente)<br/>SessionManager · StimulusController<br/>SudsManager · FadeController<br/>NetworkClient · ConsoleLink<br/>PlayerRig + cámara · UI"]
        Neutral["Escena Neutral<br/>prado (lugar seguro)"]
        Acro["Escena Acrophobia<br/>cañón + puente"]
        Boot -- "carga aditiva + fundido" --> Neutral
        Boot -- "carga aditiva + fundido" --> Acro
    end

    subgraph Servidor["Servidor Node.js :8080"]
        Hub["Hub WebSocket<br/>(roles vr / console)"]
        Service["SessionService"]
        DB[("SQLite<br/>patients · sessions<br/>events · suds_responses")]
        API["API REST + CSV"]
        Static["Consola estática<br/>(HTML/CSS/JS + Chart.js)"]
        Hub --> Service --> DB
        API --> DB
    end

    Consola["Consola web<br/>(terapeuta)"]

    Boot <-- "WebSocket JSON" --> Hub
    Consola <-- "WebSocket JSON" --> Hub
    Consola -- "HTTP" --> API
    Consola -- "HTTP" --> Static
```

## Unity

### Escenas

- **Boot** nunca se descarga. Contiene la raíz `App` (`DontDestroyOnLoad`), con los managers, el jugador y la cámara, la UI y el `EventSystem`.
- **Neutral** y **Acrophobia** son escenas de entorno. No tienen cámara ni referencias a Boot. Cada una tiene en su raíz un `EnvironmentRoot`, que expone un `IWalkPath` y `ApplyLevel(LevelDefinition)`.
- `SessionManager` funde a negro, descarga el entorno anterior, carga el nuevo de forma aditiva y asíncrona, lo marca como escena activa (así aplica su cielo, niebla y luz ambiental), busca su `EnvironmentRoot` y coloca el rig sobre el camino.
- En el editor, si das Play en Neutral o Acrophobia, `StartupOptions` carga primero Boot y luego entra en esa escena.

### Comunicación entre sistemas

```mermaid
flowchart TB
    Input["IPlayerInputSource<br/>(KeyboardMouseInputSource)"] --> Rig[PlayerRig]
    Input --> Calm[CalmShortcut] --> Session
    Input --> Suds[SudsPanel]
    Operator["OperatorInput (F1, 1–4)"] --> Panel[OperatorPanel]
    Panel --> Session[SessionManager]
    Panel --> Stim[StimulusController]
    Link[ConsoleLink] --> Session
    Link --> Stim
    Link --> SudsM[SudsManager]
    Net[NetworkClient] <--> Link
    Stim -- "escribe" --> State[("StimulusState<br/>(ScriptableObject)")]
    State -- "lee cada frame" --> Env["AcrophobiaEnvironment<br/>puente · fondo · viento · niebla · audio"]
    Session -- "eventos C#" --> Hud[HUD / Intro / Calma]
    SudsM -- "Answered" --> Link
```

- **Eventos C#** para avisos dentro de Boot: `StateChanged`, `CalmTriggered`, `LevelEntered`, `Answered` y `TargetsChanged`.
- **Canal en ScriptableObject** (`StimulusState`) para cruzar escenas: el controlador de Boot escribe y los entornos leen. Ninguna escena guarda una referencia a un manager.
- **`ConsoleLink`** es el único que conoce el protocolo. Traduce mensajes a llamadas (`GoToLevel`, `SetTarget`, `TriggerCalm`, `Request`) y eventos a mensajes. Los managers no saben que existe la red.

### Datos

| Asset | Contenido |
|---|---|
| `Data/Levels/Level1..4` (`LevelDefinition`) | Nombre, descripción, indicación, rango permitido sobre el camino, vista inicial, tabla faltante y estímulos por defecto. |
| `Data/Levels/LevelCatalog` | Lista ordenada de niveles. Agregar un nivel es agregar un asset aquí. |
| `Data/StimulusSettings` | Curvas y rangos que convierten 0–100 en metros, Hz, densidad de niebla, partículas por segundo y volumen. |
| `Data/SudsSettings` | Intervalo (30 s en la demo), valor inicial y paso. |
| `Data/NetworkSettings` | URL del servidor (se sobrescribe con `-server`) e intervalo de los reportes. |
| `Data/UiTheme` | Fuentes y paleta. |

### Entrada y el paso a VR

`IPlayerInputSource` abstrae el dispositivo del paciente: mirar, moverse, calma, confirmar, ajustar un valor y pausa. Para pasar a Meta Quest 3:

1. Implementar `XrInputSource : IPlayerInputSource` con `DrivesHeadPose = true` (la cámara la mueve el visor, no el mouse).
2. Reemplazar el `Camera Pivot` del rig por un XR Origin. `PlayerRig` sigue moviendo la raíz sobre el `IWalkPath` y ya no aplica el *yaw/pitch* del mouse cuando `DrivesHeadPose` es verdadero.
3. Agregar `TrackedDeviceGraphicRaycaster` (XR Interaction Toolkit) a cada ventana para que el rayo del control pueda pulsar botones y arrastrar la barra. Las ventanas ya están en *World Space* y el fundido ya es un quad pegado a la cámara.

`OperatorInput` (F1 y 1–4) queda en el teclado del operador.

### Ventanas flotantes

Toda la interfaz son ventanas en *World Space*, porque las capas de pantalla no existen en un visor.

- Cada vista (`HudView`, `IntroView`, `CalmView`, `SudsPanel`, `PauseMenu`, `OperatorPanel`) es un Canvas propio con un `FloatingWindow`. La vista declara su tamaño, su posición respecto de la mirada (`WindowPlacement`) y su orden de dibujo.
- `FloatingWindow` mantiene la ventana a 1,25 m de los ojos, derecha y mirando al usuario. Su posición se mide desde la mirada (giro y elevación), así una ventana se abre donde el usuario está mirando, aunque mire hacia abajo desde el puente. Sigue la mirada con retraso: solo se mueve cuando el usuario mira a más de cierto ángulo (30° en las ventanas, 12° en la barra de estado). Al abrirse vuelve a colocarse delante.
- Las ventanas interactivas tienen una barra (`WindowGrabBar`) para moverlas sobre una esfera alrededor de la cabeza. Recibe un rayo: el de la cámara por el mouse o, en el visor, el del control.
- La cámara del mundo no ve la capa UI. Una cámara *overlay* hija de ella dibuja solo esa capa después de limpiar la profundidad, así nada del entorno tapa una ventana.
- `CameraVeil` es un quad a 12 cm de la cámara (shader `Acrofobia/Veil`). Hay dos: el fundido, que dibuja la cámara de UI encima de todo, y el oscurecido de las ventanas modales (`ModalFocus.Open(owner, dim)`), que dibuja la cámara del mundo debajo de las ventanas.

| Ventana | Posición | Se mueve |
|---|---|---|
| Barra de estado y aviso del nivel | 28° bajo la mirada | No |
| Tutorial | Al frente, 6° abajo | Sí |
| Calma | Al frente, 2° abajo | Sí |
| Escala SUDS, pausa | Al frente, 2° abajo; oscurecen el mundo | Sí |
| Panel del operador (F1) | 34° a la izquierda | Sí |

### Entorno procedural

- **Cañón:** heightmap de 2049² generado en el editor (`CanyonLayout`), con garganta, estratos, borde redondeado y montañas, más una capa de texturas según la pendiente y pinos.
- **Fondo móvil** (`CanyonFloor`): una franja que sigue el cauce, con río y rocas. El estímulo de altura la mueve en Y, de 10 a 150 m bajo el puente.
- **Puente** (`SuspensionBridge` + `BridgeShape`): catenaria resuelta por bisección; el balanceo es un seno más ruido aplicado como desplazamiento lateral y giro. Las tablas, cuerdas (`RopeTube`) y tirantes se reposicionan cada frame con la misma función que usa el jugador para caminar, así que nunca se desincronizan.
- **Audio:** viento y pájaros sintetizados en `OnAudioFilterRead`, sin clips.

## Servidor

| Módulo | Responsabilidad |
|---|---|
| `protocol.js` | Tipos, validación y normalización de payloads. |
| `hub.js` | Conexiones, roles, enrutamiento, heartbeat y reemplazo de la VR. |
| `sessionService.js` | Ciclo de vida de la sesión (solo una activa; se retoma tras reiniciar), qué se persiste y el resumen. |
| `db/` | Esquema SQLite y repositorio con *prepared statements*. |
| `api.js`, `csv.js` | API REST y exportación. |

La persistencia de `state.update` se filtra: solo se guarda cuando cambian la escena, el nivel, los objetivos o el intervalo, para no escribir una fila cada 3 s.

## Pruebas

| Suite | Qué cubre | Cómo ejecutarla |
|---|---|---|
| Unity EditMode (39) | Catenaria, mezclador de estímulos, escala SUDS, protocolo JSON, URL por línea de comandos, cola offline, geometría de las ventanas flotantes y compilación de los shaders propios. | `./tools/unity-batch.ps1 -Tests` |
| Unity PlayMode (6) | Boot → Neutral, niveles y tabla faltante, calma con el panel abierto, interpolación, respuesta SUDS y ventanas en *World Space* frente al usuario. | `./tools/unity-batch.ps1 -Tests -Platform PlayMode` |
| Servidor (4) | Validación, flujo completo con confirmación y deduplicación, CSV, `vr_offline` y reemplazo de VR. | `cd server && npm test` |
