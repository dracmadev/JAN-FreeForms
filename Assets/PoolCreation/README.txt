Aquest projecte serveix per la creació i edición de piscines en formes lliures en AR a travçes de Vuforia.
A nivel llogic funciona mitjançant punts i generant splines entre aquests, editant les curves per fer les cantonades mes suaus o rígides.

Per accedir al contingut del sistema en la carpeta PoolCreation trobareu tot el que necessiteu. PoolPresets és la carpeta que guarda les piscines prefetes en scriptables.

--CARPETES--

- PoolCreation: trobareu varies escenes, l'exemple més avançat i on he treballat principalmente està en VuforiaScene.

- Materials: trobareu els materials i shadergraphs de corona i del terra de la piscina, tant els que em vau enviar com els que vaig probar pel meu compte. Si voleu probar altres amterials recomano que els feu triplanars. IMPORTANT: PoolCreator_DepthMask és un material que poso a una mesh per devant del vas que el fa invisible, en editor no es veurà bé, pero en build si.

- Prefabs: Tots els gameobjects que necessitareu perquè funcioni el sistema de forma lliure.
	- ChangeSceneryManager: Gestor que canvia de perspectiva topdown a AR un cop la piscina esta feta la piscina.
	- Plane: Pla sobre el que podràs colocar els punts de la piscina
	-poolbuilder: Objecte amb el gestor general de llògiques, "cervell" del sistema sencer.
	- PoolMesh: Objecte amb la malla de la piscina i que s'encarrega de la llògica de generar la malla respecte la forma.
	- Poolpoint: Objecte que es genera al marcar un punt de la grid per tal de generar les piscines.
	- PresetMaker: Gestor de la creació de presets de piscines. Crea i els guarda en la carpeta de PoolPresets.
	- Settings:UI amb els botons i sliders que faig servir per a la edición de variables com profunditat o amplitud de la piscina.
 
Scripts: trobareu tots els scripts de les llògiques del sistema.
	- Pool BuilderController: Gestor principal de llògiques: gestiona l colocacio de punts, la generacio de piscines i controlador d'estats (creacio, edicio…)
	- CameraTypeChanger: Guarda dues cameres pels dos estats: Top-Down i AR.
	- PoolContourLineRenderer: Connecta els PoolPoints amb un lineRenderer. Crec que podrieu no fer-lo servir però us el deixo per testeig.
	- PoolCoronaGenerator: Crea i edita la corona, així com una faldilla invisible que amaga el vas de la piscina perquè no es vegi com travessa el terra des de fora.
	- PoolGrid: Genera la grid per el top-down i snappeja els punts a aquesta per la edición. també gestiona les mides de la grid.
	- PoolMeshGenerator: Genera la mesh de la piscina un cop aquesta està creada.
	- PoolPoint: Controla la selecció i desplaçament dels punts.
	- PoolPreset: Guarda els presets de piscines dins de la carpeta de PoolPresets
	- PoolPresetDropdown: Controla el dropdown que genera els presets guardats quan els selecciones
	- PoolSplineMath: Llogica que regula les curves de les splines generades pels poolpoints
	- ScreenOrientationwatcher: Comprova si estas en panorámica o portrait
	- SimplePolygonTriangulator: "apoyo" per la generacio de triangles en la mesh de la piscina.
	- UIController: Gestiona la Aparicio i desaparicio de segons quins botons de la UI quan crees o edites la piscina.