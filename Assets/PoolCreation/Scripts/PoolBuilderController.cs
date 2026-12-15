using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using Vuforia;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace PoolCreator
{
    public class PoolBuilderController : MonoBehaviour
    {
        enum Mode { Placing, Editing }
        enum Phase { TopDownEditing, WaitingForArPlacement, ArPlaced }

        [Header("Referencias")]
        public Camera arCamera;
        public GameObject pointPrefab;
        public PoolMeshGenerator meshGenerator;
        public PoolContourLineRenderer contourLine; 
        public PoolCoronaGenerator coronaGenerator; 
        [Tooltip("Escalera de obra adosada a la pared. Opcional: si se deja vacío, se crea sola la primera vez que se llama a AddStairs (con el material de la malla de la piscina).")]
        public PoolStairsGenerator stairsGenerator;
        
        [Tooltip("Opcional. Si está asignada y activa (grid.IsActive), tanto colocar puntos nuevos como arrastrar puntos existentes se ajusta a sus nodos. Solo se consulta en top-down (Placing/Editing); no afecta a la edición ya colocada en AR.")]
        public PoolGrid grid;
        [Tooltip("El PlaneFinderBehaviour de Vuforia (el de GameObject > Vuforia Engine > Ground Plane > Plane Finder). Solo se usa en las fases AR (WaitingForArPlacement/ArPlaced); el modo top-down no lo necesita para nada.")]
        public PlaneFinderBehaviour vuforiaPlaneFinder;

        [Header("Presets de piscinas prehechas")]
        [Tooltip("Presets disponibles para el Dropdown de la UI (ver PoolPresetDropdown). El índice que recibe LoadPreset(int) es la posición dentro de este array, así que debe rellenarse el Dropdown en el mismo orden.")]
        public PoolPreset[] availablePresets;
        [Tooltip("Dónde aparece la piscina al cargar un preset (su centroide se coloca aquí). Si se deja vacío, se usa el origen del mundo (0,0,0).")]
        public Transform presetPlacementPoint;

        [Header("Capas (layers)")]
        [Tooltip("Solo para el raycast físico del modo TOP-DOWN (contra el Quad/plano de pruebas). El plano detectado por Vuforia en AR no usa esta capa ni un Collider: se resuelve con PlaneFinderBehaviour.PerformHitTest.")]
        public LayerMask groundLayer;

        [Header("Parámetros")]
        public float closeDistanceThreshold = 0.15f;
        [Range(4, 32)] public int samplesPerSegment = 12;
        [Tooltip("ÚNICO valor de profundidad inicial (metros de mundo) de la piscina Y del faldón de la corona. Los campos `depth` del PoolMeshGenerator y `skirtDepth` del PoolCoronaGenerator los sobrescribe este controlador; no los edites a mano.")]
        public float defaultDepth = 1.5f;
        [Tooltip("Tope global del factor de tangente (roundness del punto × este valor). 0.4 da casi un círculo con 4 puntos; no subir de ~0.5 o la curva puede plegarse en tramos cortos.")]
        public float maxTangentSmoothing = 0.4f;
        [Tooltip("Solo visual: distancia mínima a la que se dibujan los handles de tangente respecto al punto. No cambia la forma de la curva.")]
        public float minTangentHandleDistance = 0.15f;

        [Header("Edición táctil")]
        [Tooltip("Radio en píxeles de pantalla dentro del cual un toque cuenta como \"sobre\" un punto.")]
        public float handleTapRadiusPixels = 60f;

        [Header("Eventos de selección (para UI)")]
        [Tooltip("Se invoca con true/false al (de)seleccionar algo. Puedes apuntarlo directamente a GameObject.SetActive(bool) del slider de redondez en el Inspector.")]
        public UnityEvent<bool> onSelectionChanged;
        [Tooltip("Se invoca con el roundness a mostrar al cambiar la selección. Apúntalo a Slider.SetValueWithoutNotify(float) para evitar bucles con OnValueChanged.")]
        public UnityEvent<float> onSelectionRoundnessChanged;

        [Header("Escalera de obra (para UI)")]
        [Tooltip("Se invoca con true al añadir la escalera y con false al quitarla. Útil para mostrar/ocultar los sliders de la escalera.")]
        public UnityEvent<bool> onStairsChanged;
        [Tooltip("Se invoca con la posición actual de la escalera (0..1 del perímetro) cada vez que cambia por código (al añadirla o centrarla). Apúntalo a Slider.SetValueWithoutNotify(float).")]
        public UnityEvent<float> onStairsPositionChanged;
        [Tooltip("Se invoca con la largada máxima posible (m) cada vez que se regenera la escalera. Apúntalo, si quieres, a Slider.maxValue del slider de largada.")]
        public UnityEvent<float> onStairsMaxLengthChanged;

        [Header("Eventos AR (para UI)")]
        [Tooltip("Se invoca con true al entrar en modo AR a la espera de un toque para colocar la piscina, y con false en cuanto se coloca. Útil para mostrar/ocultar un texto tipo \"Toca el plano para colocar tu piscina\".")]
        public UnityEvent<bool> onWaitingForArPlacementChanged;

        readonly List<PoolPoint> _points = new List<PoolPoint>();
        readonly List<PoolPoint> _selected = new List<PoolPoint>();
        Mode _mode = Mode.Placing;
        Phase _phase = Phase.TopDownEditing;
        bool _isDragging;
        Vector3 _lastDragWorldPoint;      // usado por el arrastre libre (sin grid), delta incremental frame a frame
        Vector3 _dragRawAnchorStart;      // usado por el arrastre con grid: raycast SIN snapear del momento de empezar a arrastrar
        readonly List<Vector3> _dragStartPositions = new List<Vector3>(); // posición de cada _selected[i] al empezar el arrastre

        float _arPlaneY;                 // altura (mundo) del plano de arrastre en AR, fijada al colocar la piscina
        [Tooltip("En AR, tras colocar la piscina, el arrastre de puntos usa un rayo de la cámara contra un plano horizontal (no un hit test de Vuforia por frame). Desmárcalo para volver al comportamiento anterior.")]
        public bool useCameraRayInAr = true;
        Vector3 _lastVuforiaHitPosition; // rellenado por OnVuforiaHitTest cada vez que PerformHitTest encuentra plano bajo el punto pedido
        bool _vuforiaHitValid;

        /// <summary>¿Debe aplicarse el snapping a la rejilla ahora mismo? Solo en top-down (Placing/Editing), nunca en AR.</summary>
        bool GridSnapActive => _phase == Phase.TopDownEditing && grid != null && grid.IsActive;

        void Start()
        {
            if (arCamera == null) arCamera = Camera.main;
            SetDepthValue(defaultDepth);

            if (grid != null) grid.onCellSizeChanged.AddListener(OnGridScaleChanged);

            if (vuforiaPlaneFinder != null)
            {
                // Modo INTERACTIVE: el PlaneFinder no escanea solo ni mueve un reticle automáticamente;
                // somos nosotros quienes pedimos un hit test en cada toque/frame de arrastre, igual que
                // antes hacíamos con Physics.Raycast. Esto es justo lo que sugiere la propia documentación
                // de Vuforia para quien quiera controlar el hit test desde su propia UI/input.
                vuforiaPlaneFinder.HitTestMode = HitTestMode.INTERACTIVE;
                vuforiaPlaneFinder.OnInteractiveHitTest.AddListener(OnVuforiaHitTest);
            }
        }

        /// <summary>
        /// La rejilla cambió de tamaño de celda: escala los puntos ya colocados respecto al origen
        /// de la rejilla (cada punto conserva su casilla) y regenera tangentes, malla, corona y
        /// trazo. La profundidad no se toca (se controla con su propio slider). Solo en top-down.
        /// </summary>
        void OnGridScaleChanged(float ratio)
        {
            if (_phase != Phase.TopDownEditing || _points.Count == 0) return;

            foreach (var p in _points)
                p.transform.position = grid.ScalePointAboutOrigin(p.transform.position, ratio);

            RecalculateAllTangents();
            if (_mode == Mode.Editing) RebuildMesh();
            UpdateContourLine();
        }

        /// <summary>Recibe el resultado de PlaneFinderBehaviour.PerformHitTest (ver RaycastGround).</summary>
        void OnVuforiaHitTest(HitTestResult result)
        {
            _lastVuforiaHitPosition = result.Position;
            _vuforiaHitValid = true;
        }

        void Update()
        {
            switch (_phase)
            {
                case Phase.TopDownEditing:
                    if (_mode == Mode.Placing) UpdatePlacing();
                    else UpdateEditing();
                    break;
                case Phase.WaitingForArPlacement:
                    UpdateArPlacement();
                    break;
                case Phase.ArPlaced:
                    // Se reutiliza la misma edición multiselección/arrastre que en top-down,
                    // ahora con arCamera apuntando a la ARCamera (lo hace CameraTypeChanger).
                    UpdateEditing();
                    break;
            }
        }

        // ---------- Entrada unificada (ratón en editor + táctil en build), vía New Input System ----------
        // Requiere que el paquete Input System esté instalado (ya lo trae la plantilla Mobile AR).
        // No depende de Active Input Handling: funciona aunque esté puesto solo en "Input System Package (New)".

        bool PointerDown(out Vector2 pos)
        {
            if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame)
            {
                pos = Touchscreen.current.primaryTouch.position.ReadValue(); return true;
            }
            if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
            {
                pos = Mouse.current.position.ReadValue(); return true;
            }
            pos = default; return false;
        }

        bool PointerHeld(out Vector2 pos)
        {
            if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.isPressed)
            {
                pos = Touchscreen.current.primaryTouch.position.ReadValue(); return true;
            }
            if (Mouse.current != null && Mouse.current.leftButton.isPressed)
            {
                pos = Mouse.current.position.ReadValue(); return true;
            }
            pos = default; return false;
        }

        bool PointerUp()
        {
            if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasReleasedThisFrame) return true;
            if (Mouse.current != null && Mouse.current.leftButton.wasReleasedThisFrame) return true;
            return false;
        }

        /// <summary>
        /// ¿Está el toque/clic actual sobre un elemento de UI (botón, slider...)? Si lo está,
        /// no debe procesarse como interacción con el plano o los puntos. Con la New Input
        /// System hay que pasar el id del touch explícitamente; con ratón basta la versión
        /// sin parámetros.
        /// </summary>
        bool IsPointerOverUI()
        {
            if (EventSystem.current == null) return false;

            if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.isPressed)
            {
                int touchId = Touchscreen.current.primaryTouch.touchId.ReadValue();
                return EventSystem.current.IsPointerOverGameObject(touchId);
            }
            return EventSystem.current.IsPointerOverGameObject();
        }

        /// <summary>
        /// Da el punto de MUNDO bajo `screenPos`, sea cual sea el motor AR activo:
        /// - En top-down (TopDownEditing): Physics.Raycast de toda la vida, contra el
        ///   Quad/plano de pruebas en la capa `groundLayer`. No tiene nada que ver con Vuforia.
        /// - En AR (WaitingForArPlacement/ArPlaced): hit test de Vuforia contra el Ground
        ///   Plane detectado, vía `vuforiaPlaneFinder.PerformHitTest`.
        /// </summary>
        bool RaycastGround(Vector2 screenPos, out Vector3 worldPoint)
        {
            if (_phase == Phase.TopDownEditing)
            {
                Ray ray = arCamera.ScreenPointToRay(screenPos);
                if (Physics.Raycast(ray, out var hit, 200f, groundLayer))
                {
                    worldPoint = hit.point;
                    return true;
                }
                worldPoint = default;
                return false;
            }

            // Ya colocada en AR: se arrastra contra un plano horizontal a la altura donde se colocó
            // la piscina, usando el rayo de la propia cámara (igual que en top-down). Así el
            // movimiento no depende de cómo Vuforia entregue la posición del hit test (era lo que
            // invertía un eje al arrastrar) y es más estable que repetir un hit test cada frame.
            if (_phase == Phase.ArPlaced && useCameraRayInAr && arCamera != null)
            {
                Ray ray = arCamera.ScreenPointToRay(screenPos);
                var plane = new Plane(Vector3.up, new Vector3(0f, _arPlaneY, 0f));
                if (plane.Raycast(ray, out float enter) && enter > 0f)
                {
                    worldPoint = ray.GetPoint(enter);
                    return true;
                }
                worldPoint = default;
                return false;
            }

            return PerformVuforiaHitTest(screenPos, out worldPoint);
        }

        /// <summary>
        /// PerformHitTest no devuelve el resultado directamente: lo entrega de forma SÍNCRONA
        /// a través de OnInteractiveHitTest (ver Start/OnVuforiaHitTest), así que aquí lo
        /// capturamos en una variable y lo leemos justo después de pedirlo. Si no hay ningún
        /// plano detectado bajo ese punto de pantalla, el evento simplemente no se dispara.
        /// </summary>
        bool PerformVuforiaHitTest(Vector2 screenPos, out Vector3 worldPoint)
        {
            worldPoint = default;
            if (vuforiaPlaneFinder == null) return false;

            _vuforiaHitValid = false;
            vuforiaPlaneFinder.PerformHitTest(screenPos);

            if (!_vuforiaHitValid) return false;
            worldPoint = _lastVuforiaHitPosition;
            return true;
        }

        // ---------- Modo colocación ----------

        void UpdatePlacing()
        {
            if (!PointerDown(out var screenPos)) return;
            if (IsPointerOverUI()) return; // el toque era para un botón/slider, no para el plano
            if (!RaycastGround(screenPos, out var worldPoint)) return;
            if (GridSnapActive) worldPoint = grid.SnapPoint(worldPoint);

            if (_points.Count > 2 &&
                Vector3.Distance(worldPoint, _points[0].transform.position) <= closeDistanceThreshold)
            {
                ClosePool();
                return;
            }

            AddPoint(worldPoint);
        }

        void AddPoint(Vector3 worldPos)
        {
            var go = Instantiate(pointPrefab, worldPos, Quaternion.identity);
            var p = go.GetComponent<PoolPoint>();
            p.SetSelected(false);
            _points.Add(p);
            RecalculateAllTangents();
            UpdateContourLine();
        }

        void ClosePool()
        {
            _mode = Mode.Editing;
            RecalculateAllTangents();
            RebuildMesh();
            UpdateContourLine();
        }

        // ---------- Modo AR: esperar un toque y reaparecer la piscina ahí ----------

        void UpdateArPlacement()
        {
            if (!PointerDown(out var screenPos)) return;
            if (IsPointerOverUI()) return; // el toque era para un botón/slider, no para el plano
            if (!RaycastGround(screenPos, out var worldPoint)) return;

            PlacePoolAt(worldPoint);
        }

        /// <summary>
        /// Traslada TODA la piscina (todos los puntos, no solo los seleccionados) para que su
        /// centroide caiga en `worldPoint`, y la hace visible. Es la misma operación que el
        /// arrastre en grupo del modo edición (mover + recalcular tangentes + regenerar mesh,
        /// corona y trazo), así que no hace falta mover ningún Transform padre ni rehacer nada
        /// desde cero: la malla y la corona se generan siempre a partir de la posición actual
        /// de los puntos en mundo.
        /// </summary>
        void PlacePoolAt(Vector3 worldPoint)
        {
            Vector3 delta = worldPoint - ComputeCentroid();
            foreach (var p in _points) p.transform.position += delta;

            RecalculateAllTangents();
            RebuildMesh();
            UpdateContourLine();

            _arPlaneY = worldPoint.y;
            SetPoolVisible(true);
            _phase = Phase.ArPlaced;
            onWaitingForArPlacementChanged?.Invoke(false);
        }

        Vector3 ComputeCentroid()
        {
            Vector3 sum = Vector3.zero;
            foreach (var p in _points) sum += p.transform.position;
            return sum / _points.Count;
        }

        /// <summary>Muestra u oculta TODA la piscina de golpe: puntos, malla, corona y trazo del borde.</summary>
        void SetPoolVisible(bool visible)
        {
            foreach (var p in _points) p.gameObject.SetActive(visible);
            if (meshGenerator != null) meshGenerator.gameObject.SetActive(visible);
            if (coronaGenerator != null) coronaGenerator.gameObject.SetActive(visible);
            if (contourLine != null) contourLine.gameObject.SetActive(visible);
            if (stairsGenerator != null) stairsGenerator.gameObject.SetActive(visible);
        }

        // ---------- Modo edición: selección múltiple + arrastre en grupo ----------

        void UpdateEditing()
        {
            if (PointerDown(out var screenPos))
            {
                if (IsPointerOverUI()) return; // el toque era para un botón/slider: no tocar la selección

                PoolPoint closest = null;
                float closestDist = handleTapRadiusPixels;
                foreach (var p in _points)
                {
                    Vector3 sp = arCamera.WorldToScreenPoint(p.transform.position);
                    if (sp.z < 0f) continue; // está detrás de la cámara, ignorar
                    float d = Vector2.Distance(sp, screenPos);
                    if (d <= closestDist)
                    {
                        closestDist = d;
                        closest = p;
                    }
                }

                if (closest != null)
                {
                    // Si ya estaba seleccionado no lo quitamos: permite arrastrar el grupo
                    // entero sin perder la selección al volver a tocar uno de sus puntos.
                    if (!_selected.Contains(closest)) AddToSelection(closest);

                    _isDragging = RaycastGround(screenPos, out _lastDragWorldPoint);
                    if (_isDragging)
                    {
                        // Instantánea para el modo con rejilla: recalculamos SIEMPRE desde este
                        // punto de partida (no frame a frame) para que el snapping no vaya
                        // acumulando desviación ni distorsione la forma del grupo seleccionado.
                        _dragRawAnchorStart = _lastDragWorldPoint;
                        _dragStartPositions.Clear();
                        foreach (var p in _selected) _dragStartPositions.Add(p.transform.position);
                    }
                    return;
                }

                // Toque en vacío: deseleccionar todo
                DeselectAll();
                return;
            }

            if (_isDragging && PointerHeld(out screenPos))
            {
                if (!IsPointerOverUI() && RaycastGround(screenPos, out var worldPoint))
                {
                    if (GridSnapActive)
                    {
                        // Delta SIN snapear desde el inicio del arrastre, aplicado a la posición
                        // ORIGINAL de cada punto y snapeado recién al final: si el grupo entero
                        // partía ya alineado con la rejilla (lo normal, si se creó con la rejilla
                        // activa), todos los puntos quedan desplazados por el mismo múltiplo de
                        // celda, así que el grupo se mueve en bloque sin deformarse. Un punto que
                        // no estuviera alineado se "corrige" a la rejilla en cuanto lo arrastras.
                        Vector3 rawDelta = worldPoint - _dragRawAnchorStart;
                        for (int i = 0; i < _selected.Count; i++)
                            _selected[i].transform.position = grid.SnapPoint(_dragStartPositions[i] + rawDelta);

                        RecalculateAllTangents();
                        RebuildMesh();
                        UpdateContourLine();
                    }
                    else
                    {
                        Vector3 delta = worldPoint - _lastDragWorldPoint;
                        if (delta.sqrMagnitude > 0f)
                        {
                            foreach (var p in _selected) p.transform.position += delta;

                            // Mover puntos también cambia la tangente de sus vecinos no seleccionados.
                            RecalculateAllTangents();
                            RebuildMesh();
                            UpdateContourLine();
                        }
                    }

                    _lastDragWorldPoint = worldPoint; // se mantiene al día en ambas ramas, por si la rejilla se alterna a mitad de arrastre
                }
            }

            if (PointerUp()) _isDragging = false;
        }

        // ---------- Selección ----------

        void AddToSelection(PoolPoint p)
        {
            if (_selected.Contains(p)) return;
            _selected.Add(p);
            p.SetSelected(true);
            NotifySelectionChanged();
        }

        void DeselectAll()
        {
            foreach (var p in _selected) p.SetSelected(false);
            _selected.Clear();
            NotifySelectionChanged();
        }

        void NotifySelectionChanged()
        {
            bool hasSelection = _selected.Count > 0;
            onSelectionChanged?.Invoke(hasSelection);
            onSelectionRoundnessChanged?.Invoke(hasSelection ? _selected[0].roundness : 0f);
        }

        // ---------- Tangentes ----------

        /// <summary>
        /// Recalcula la tangente de cada punto indicado a partir de sus vecinos actuales y de
        /// su propio `roundness`. Se usa tanto para todos los puntos (tras mover algo o cambiar
        /// de modo) como para un subconjunto (p. ej. solo los seleccionados, tras mover el slider).
        /// </summary>
        void RecalculateTangentsFor(IEnumerable<PoolPoint> subset)
        {
            int n = _points.Count;
            if (n == 0) return;
            bool closed = _mode == Mode.Editing;

            foreach (var p in subset)
            {
                int i = _points.IndexOf(p);
                if (i < 0) continue;

                Vector3 prev, next;
                if (closed)
                {
                    prev = _points[(i - 1 + n) % n].transform.position;
                    next = _points[(i + 1) % n].transform.position;
                }
                else
                {
                    prev = _points[Mathf.Max(i - 1, 0)].transform.position;
                    next = _points[Mathf.Min(i + 1, n - 1)].transform.position;
                }

                p.minHandleDisplayDistance = minTangentHandleDistance;
                p.SetAutoTangents(prev, next, maxTangentSmoothing);
            }
        }

        void RecalculateAllTangents() => RecalculateTangentsFor(_points);

        void RebuildMesh()
        {
            var contour = PoolSplineMath.EvaluateClosedSpline(_points, samplesPerSegment);
            meshGenerator.Generate(contour);
            if (coronaGenerator != null) coronaGenerator.Generate(contour);
            if (stairsGenerator != null)
            {
                stairsGenerator.Generate(contour, samplesPerSegment, meshGenerator != null ? meshGenerator.depth : defaultDepth);
                if (stairsGenerator.hasStairs) onStairsMaxLengthChanged?.Invoke(stairsGenerator.MaxLength);
            }
        }

        /// <summary>Fija la profundidad de la piscina y del faldón a la vez (sin regenerar nada).</summary>
        void SetDepthValue(float depth)
        {
            depth = Mathf.Max(0.1f, depth);
            if (meshGenerator != null) meshGenerator.depth = depth;
            if (coronaGenerator != null) coronaGenerator.skirtDepth = depth;
        }

        /// <summary>
        /// Mantiene el trazo del borde (LineRenderer) sincronizado con el estado actual:
        /// sigue la curva abierta mientras se colocan puntos, y la curva cerrada una vez
        /// cerrada la piscina.
        /// </summary>
        void UpdateContourLine()
        {
            if (contourLine == null) return;

            if (_points.Count == 0)
            {
                contourLine.Clear();
                return;
            }

            bool closed = _mode == Mode.Editing;
            var linePoints = closed
                ? PoolSplineMath.EvaluateClosedSpline(_points, samplesPerSegment)
                : PoolSplineMath.EvaluateOpenSpline(_points, samplesPerSegment);

            contourLine.SetPoints(linePoints, closed);
        }

        // ---------- API pública (para conectar botones/sliders de UI) ----------

        /// <summary>
        /// Termina la edición en top-down y deja la herramienta a la espera de un toque en el
        /// plano AR para reaparecer la piscina ahí. Pensado para engancharlo al botón
        /// "Finish Editing" JUNTO a CameraTypeChanger.SwapToARMode (dos entradas en el mismo
        /// OnClick, o llamar a este método desde dentro de SwapToARMode si prefieres un único
        /// punto de entrada -ver el CameraTypeChanger actualizado-).
        /// Si la piscina todavía no estaba cerrada pero hay al menos 3 puntos, se cierra sola;
        /// si no hay puntos suficientes, no hace nada (te deja seguir en top-down).
        /// </summary>
        public void FinishEditing()
        {
            if (_phase != Phase.TopDownEditing) return;

            if (_mode == Mode.Placing)
            {
                if (_points.Count < 3) return; // nada que mostrar en AR todavía
                ClosePool();
            }

            DeselectAll();
            SetPoolVisible(false);
            _phase = Phase.WaitingForArPlacement;
            onWaitingForArPlacementChanged?.Invoke(true);
        }

        /// <summary>
        /// Opcional: vuelve al modo de edición en top-down desde AR, ocultando de nuevo la
        /// piscina hasta el próximo FinishEditing. Útil si añades un botón "Editar de nuevo"
        /// junto al que vuelve a activar la TopDownCamera en CameraTypeChanger.
        /// </summary>
        public void BackToTopDownEditing()
        {
            if (_phase == Phase.TopDownEditing) return;
            SetPoolVisible(true);
            DeselectAll();
            _phase = Phase.TopDownEditing;
            onWaitingForArPlacementChanged?.Invoke(false);
        }

        /// <summary>
        /// Cierra la piscina manualmente (botón de UI), sin necesidad de tocar cerca del
        /// primer punto. Requiere al menos 3 puntos colocados.
        /// </summary>
        public void CloseManually()
        {
            if (_phase != Phase.TopDownEditing || _mode != Mode.Placing) return;
            if (_points.Count < 3) return; // hacen falta al menos 3 puntos para un contorno válido
            ClosePool();
        }

        public void UndoLastPoint()
        {
            if (_phase != Phase.TopDownEditing || _mode != Mode.Placing || _points.Count == 0) return;
            var last = _points[_points.Count - 1];
            _points.RemoveAt(_points.Count - 1);
            _selected.Remove(last);
            Destroy(last.gameObject);
            RecalculateAllTangents();
            UpdateContourLine();
        }

        public void SetDepth(float depth)
        {
            if (_mode != Mode.Editing) return;
            SetDepthValue(depth);
            RebuildMesh(); // regenera piscina, faldón y máscara con la misma profundidad
        }

        /// <summary>
        /// Edita la redondez (0 = esquina recta, 1 = máximo redondeo) SOLO de los puntos
        /// actualmente seleccionados; el resto de la piscina no se ve afectada. No hace nada
        /// si no hay ningún punto seleccionado. Pensado para el OnValueChanged de un Slider
        /// cuya visibilidad gestionas con onSelectionChanged.
        /// </summary>
        public void SetSelectionRoundness(float value)
        {
            if (_selected.Count == 0) return;
            float v = Mathf.Clamp01(value);
            foreach (var p in _selected) p.roundness = v;

            RecalculateTangentsFor(_selected);
            if (_mode == Mode.Editing) RebuildMesh();
            UpdateContourLine();
        }

        /// <summary>
        /// Selecciona todos los puntos si no estaban todos ya seleccionados; si ya lo estaban,
        /// deselecciona todo. Pensado para un único botón de UI "Seleccionar/deseleccionar todo".
        /// </summary>
        public void ToggleSelectAll()
        {
            if (_mode != Mode.Editing || _points.Count == 0) return;

            bool allSelected = _selected.Count == _points.Count;
            if (allSelected)
            {
                DeselectAll();
                return;
            }

            foreach (var p in _points)
            {
                if (_selected.Contains(p)) continue;
                _selected.Add(p);
                p.SetSelected(true);
            }
            NotifySelectionChanged();
        }

        /// <summary>
        /// Activa/desactiva la rejilla de snapping (botón de UI "Activar/desactivar grid").
        /// No hace nada si no hay ninguna `PoolGrid` asignada. Equivalente a llamar
        /// directamente a `PoolGrid.Toggle()` -esta función solo evita el null-check en la UI.
        /// </summary>
        public void ToggleGrid() => grid?.Toggle();

        /// <summary>
        /// Slider de escala de la rejilla (OnValueChanged float). Redondea a múltiplos de
        /// PoolGrid.scaleStep (5) y escala con ella los puntos ya colocados / la piscina.
        /// </summary>
        public void SetGridScale(float rawValue) => grid?.SetScale(rawValue);

        /// <summary>
        /// Carga un preset prehecho (índice dentro de `availablePresets`, el que entrega el
        /// Dropdown de la UI — ver PoolPresetDropdown) y lo coloca con su centroide en
        /// `presetPlacementPoint`. Sustituye lo que hubiera en edición en ese momento (como
        /// empezar una piscina nueva desde cero, pero partiendo de una forma ya hecha en vez de
        /// un contorno vacío). A partir de ahí, la piscina cargada es una más: se puede seguir
        /// seleccionando, arrastrando y redondeando con el resto del sistema de edición, sin
        /// ningún cambio frente a una creada a mano.
        /// Solo tiene efecto en top-down (igual que crear a mano); no hace nada en las fases AR.
        /// </summary>
        public void LoadPreset(int index)
        {
            if (_phase != Phase.TopDownEditing) return;
            if (availablePresets == null || index < 0 || index >= availablePresets.Length) return;

            var preset = availablePresets[index];
            if (preset == null || !preset.IsValid) return;

            ResetTool(); // limpia cualquier piscina/selección previa y deja el estado base conocido

            Vector3 storedCentroid = Vector3.zero;
            foreach (var pd in preset.points) storedCentroid += pd.worldPosition;
            storedCentroid /= preset.points.Length;

            Vector3 targetOrigin = presetPlacementPoint != null ? presetPlacementPoint.position : Vector3.zero;
            Vector3 delta = targetOrigin - storedCentroid;

            foreach (var pd in preset.points)
            {
                var go = Instantiate(pointPrefab, pd.worldPosition + delta, Quaternion.identity);
                var p = go.GetComponent<PoolPoint>();
                p.roundness = pd.roundness;
                p.SetSelected(false);
                _points.Add(p);
            }

            SetDepthValue(preset.depth);
            ClosePool(); // la damos por cerrada directamente: recalcula tangentes y genera mesh/corona/trazo

            if (preset.stairs.hasStairs)
            {
                var st = EnsureStairsGenerator();
                st.startParam = preset.stairs.startParam;
                st.length = preset.stairs.length;
                st.stepCount = Mathf.Max(1, preset.stairs.stepCount);
                st.riserHeight = preset.stairs.riserHeight;
                st.treadDepth = preset.stairs.treadDepth;
                st.hasStairs = true;
                RebuildMesh();
                onStairsChanged?.Invoke(true);
                onStairsPositionChanged?.Invoke(st.GetStartFraction());
            }
        }

        /// <summary>
        /// Guarda la piscina actual (tal cual está, con sus puntos y su redondez) como un nuevo
        /// asset `PoolPreset` en `Assets/PoolPresets/`. Pensado para un botón "Guardar como
        /// preset" en una UI de autoría EN EL EDITOR (Play Mode, cámara top-down, el mismo
        /// flujo de crear/editar de siempre) — no hace nada útil en un build de dispositivo, ya
        /// que escribir assets requiere el Editor. Exige la piscina cerrada (al menos 3 puntos).
        /// </summary>
        public void SaveAsPreset(string presetName)
        {
#if UNITY_EDITOR
            if (_phase != Phase.TopDownEditing || _mode != Mode.Editing || _points.Count < 3)
            {
                Debug.LogWarning("PoolBuilderController.SaveAsPreset: cierra la piscina en top-down (mínimo 3 puntos) antes de guardarla como preset.");
                return;
            }

            var preset = ScriptableObject.CreateInstance<PoolPreset>();
            preset.displayName = string.IsNullOrEmpty(presetName) ? name : presetName;
            preset.depth = meshGenerator != null ? meshGenerator.depth : defaultDepth;
            preset.points = new PoolPreset.PointData[_points.Count];
            for (int i = 0; i < _points.Count; i++)
            {
                preset.points[i] = new PoolPreset.PointData
                {
                    worldPosition = _points[i].transform.position,
                    roundness = _points[i].roundness
                };
            }
            if (stairsGenerator != null && stairsGenerator.hasStairs)
            {
                preset.stairs = new PoolPreset.StairsData
                {
                    hasStairs = true,
                    startParam = stairsGenerator.startParam,
                    length = stairsGenerator.length,
                    stepCount = stairsGenerator.stepCount,
                    riserHeight = stairsGenerator.riserHeight,
                    treadDepth = stairsGenerator.treadDepth
                };
            }

            const string folder = "Assets/PoolPresets";
            if (!AssetDatabase.IsValidFolder(folder))
                AssetDatabase.CreateFolder("Assets", "PoolPresets");

            string safeName = string.IsNullOrEmpty(presetName) ? "NuevoPoolPreset" : presetName;
            string path = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{safeName}.asset");
            AssetDatabase.CreateAsset(preset, path);
            AssetDatabase.SaveAssets();
            Debug.Log($"Preset de piscina guardado en {path}");
#else
            Debug.LogWarning("Guardar presets de piscina solo está disponible en el Editor de Unity.");
#endif
        }

        public void ResetTool()
        {
            foreach (var p in _points) Destroy(p.gameObject);
            _points.Clear();
            _selected.Clear();
            _isDragging = false;
            _mode = Mode.Placing;
            if (_phase != Phase.TopDownEditing) onWaitingForArPlacementChanged?.Invoke(false);
            _phase = Phase.TopDownEditing;
            SetPoolVisible(true); // por si se reinicia estando oculta a la espera de colocación en AR
            if (contourLine != null) contourLine.Clear();
            if (coronaGenerator != null) coronaGenerator.Clear();
            if (stairsGenerator != null)
            {
                bool had = stairsGenerator.hasStairs;
                stairsGenerator.hasStairs = false;
                stairsGenerator.Clear();
                if (had) onStairsChanged?.Invoke(false);
            }
            
            NotifySelectionChanged();
        }

        // ---------- Escalera de obra ----------

        bool CanEditStairs => _mode == Mode.Editing && _points.Count >= 3;
        bool HasStairs => stairsGenerator != null && stairsGenerator.hasStairs;

        /// <summary>Crea el GameObject de la escalera si no hay ninguno asignado.</summary>
        PoolStairsGenerator EnsureStairsGenerator()
        {
            if (stairsGenerator != null) return stairsGenerator;

            var go = new GameObject("PoolStairs");
            if (meshGenerator != null) go.layer = meshGenerator.gameObject.layer;
            go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            var poolRenderer = meshGenerator != null ? meshGenerator.GetComponent<MeshRenderer>() : null;
            if (poolRenderer != null) mr.sharedMaterial = poolRenderer.sharedMaterial;
            stairsGenerator = go.AddComponent<PoolStairsGenerator>();
            return stairsGenerator;
        }

        /// <summary>
        /// Añade una escalera de obra a la piscina ya cerrada. Si hay un punto seleccionado, la
        /// escalera se centra en él (así se ve cómo dobla la esquina); si no, empieza en el primer
        /// punto. Botón de UI "Añadir escalera".
        /// </summary>
        public void AddStairs()
        {
            if (!CanEditStairs) return;
            var st = EnsureStairsGenerator();
            st.hasStairs = true;
            RebuildMesh(); // primero, para que la escalera conozca el contorno actual

            int idx = _selected.Count > 0 ? _points.IndexOf(_selected[0]) : 0;
            if (_selected.Count > 0 && idx >= 0) st.CenterOnParam(idx);
            else st.startParam = 0f;
            st.Rebuild();

            onStairsChanged?.Invoke(true);
            onStairsPositionChanged?.Invoke(st.GetStartFraction());
            onStairsMaxLengthChanged?.Invoke(st.MaxLength);
        }

        /// <summary>Quita la escalera (botón "Quitar escalera").</summary>
        public void RemoveStairs()
        {
            if (!HasStairs) return;
            stairsGenerator.hasStairs = false;
            stairsGenerator.Rebuild();
            onStairsChanged?.Invoke(false);
        }

        /// <summary>Añade la escalera si no la hay y la quita si ya la hay (un único botón).</summary>
        public void ToggleStairs()
        {
            if (HasStairs) RemoveStairs();
            else AddStairs();
        }

        /// <summary>Largada de la escalera en metros, medida siguiendo la pared (slider OnValueChanged).</summary>
        public void SetStairsLength(float meters)
        {
            if (!HasStairs) return;
            stairsGenerator.SetLength(meters);
        }

        /// <summary>Dónde empieza la escalera, como fracción 0..1 del perímetro (slider OnValueChanged).</summary>
        public void SetStairsPosition(float fraction01)
        {
            if (!HasStairs) return;
            stairsGenerator.SetStartFraction(fraction01);
        }

        /// <summary>Centra la escalera en el primer punto seleccionado (botón "Escalera aquí").</summary>
        public void CenterStairsOnSelectedPoint()
        {
            if (!HasStairs || _selected.Count == 0) return;
            int idx = _points.IndexOf(_selected[0]);
            if (idx < 0) return;
            stairsGenerator.CenterOnParam(idx);
            stairsGenerator.Rebuild();
            onStairsPositionChanged?.Invoke(stairsGenerator.GetStartFraction());
        }

        /// <summary>Número de peldaños (slider con Whole Numbers). Si no caben en la profundidad, se recortan solos.</summary>
        public void SetStairsStepCount(float count)
        {
            if (!HasStairs) return;
            stairsGenerator.stepCount = Mathf.Max(1, Mathf.RoundToInt(count));
            stairsGenerator.Rebuild();
        }

        /// <summary>Fondo de cada peldaño (huella), en metros.</summary>
        public void SetStairsTreadDepth(float meters)
        {
            if (!HasStairs) return;
            stairsGenerator.treadDepth = Mathf.Max(0.05f, meters);
            stairsGenerator.Rebuild();
        }

        /// <summary>Altura de cada peldaño (tabica), en metros.</summary>
        public void SetStairsRiserHeight(float meters)
        {
            if (!HasStairs) return;
            stairsGenerator.riserHeight = Mathf.Max(0.02f, meters);
            stairsGenerator.Rebuild();
        }

        public int GetMode()
        {
            return (int)_mode;
        }
    }
}