using Godot;
using Godot.Collections;

public partial class LevelsLoader : Node
{
	Global global = Global.Get();
	public static int tempLevelNum;
	
	private Array<string> levelPaths = [];
	private Control currentMenu;
	private Node currentScene;
	private Control currentLoading;
	private Node menuParent;
	
	private bool useLoadingMenu = true;
	private PackedScene mainMenuPrefab;
	private PackedScene pauseMenuPrefab;
	private PackedScene loadingMenuPrefab;
	private PackedScene deathMenuPrefab;
	private bool mainMenuOn = true;
	private string loadingPath; //путь уровня, который сейчас грузится в фоне
	private const long NO_GC_REGION_BYTES = 64L * 1024 * 1024; //запас памяти .NET на Instantiate уровня (B-16)

	[Signal]
	public delegate void LevelLoadedEventHandler();

	[Signal]
	public delegate void SaveDataLoadedEventHandler();

	private bool loadSavedData;
	private Dictionary levelData;
	private Array deletedObjects;

	public LevelsLoader SetUseLoadingMenu(bool value)
	{
		useLoadingMenu = value;
		return this;
	}
	
	public override async void _Ready()
	{
		JoltScaleFix.Connect(GetTree());
		var levelsData = Global.LoadJsonFile("scenes/levels.json");
		levelPaths.Add("menu");
		foreach(string filePath in levelsData.Values) {
			levelPaths.Add("res://scenes/" + filePath);
		}
		
		mainMenuPrefab = GD.Load<PackedScene>("res://objects/interface/menus/MainMenu.tscn");
		pauseMenuPrefab = GD.Load<PackedScene>("res://objects/interface/menus/PauseMenu.tscn");
		loadingMenuPrefab = GD.Load<PackedScene>("res://objects/interface/menus/LoadingMenu.tscn");
		deathMenuPrefab = GD.Load<PackedScene>("res://objects/interface/menus/DeathMenu.tscn");

		await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
		
		menuParent = GetNode<Node>("Menu");
		currentMenu = menuParent.GetNode<Control>(
			menuParent.HasNode("MainMenu") ? "MainMenu" : "PauseMenu"
		);

		if (!HasNode("/root/Main/Scene")) return;
		
		//если загружена тестовая сцена
		currentScene = GetNode("/root/Main/Scene");
		mainMenuOn = false;
	}

	private void HandleCustomEvents()
	{
		if (IsInstanceValid(Global.Get().player))
		{
			Global.Get().player.Inventory.effects.OnLoadOtherLevel();
		}
	}

	private void RespawnMenu(PackedScene newMenu) 
	{
		currentMenu.QueueFree();
		currentMenu = (Control)newMenu.Instantiate();
		menuParent.AddChild(currentMenu);
		menuParent.MoveChild(currentMenu, 0);
	}

	private async void UpdateScene()
	{
		global.SetPause(this, false);
		Engine.TimeScale = 1f;
		
		if (levelPaths[tempLevelNum] == "menu") 
		{
			Input.MouseMode = Input.MouseModeEnum.Visible;
			DeleteCurrentScene();
		}
		else
		{
			if (useLoadingMenu)
			{
				currentLoading = (Control)loadingMenuPrefab.Instantiate();
				menuParent.AddChild(currentLoading);
			}
			else
			{
				useLoadingMenu = true;
			}
			
			if (loadingPath != null) return;
			loadingPath = levelPaths[tempLevelNum];
			ResourceLoader.LoadThreadedRequest(loadingPath);
			DeleteCurrentScene();
			
			await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
			
			SetProcess(true);
		}
	}

	private void DeleteCurrentScene()
	{
		if (currentScene == null) return;
		
		global.player = null;
		currentScene.QueueFree();
		currentScene = null;
	}

	private void UpdateMenu()
	{
		if (tempLevelNum != 0) 
		{
			//грузим меню паузы
			if (currentMenu.Name != "PauseMenu") 
			{
				RespawnMenu(pauseMenuPrefab);
				mainMenuOn = false;
			}
			else
			{
				MenuManager.CloseMenu(currentMenu as IMenu);
			}

			currentMenu.Visible = false;
		} else 
		{
			//грузим главное меню
			if (!mainMenuOn) 
			{
				RespawnMenu(mainMenuPrefab);
				mainMenuOn = true;
			}

			currentMenu.Visible = true; 
		}
	}

	public void ShowDeathMenu()
	{
		global.SetPause(this, true);
		RespawnMenu(deathMenuPrefab);
		currentMenu.Visible = true;
	}

	//загрузка уровня
	public void LoadLevel(int levelNum)
	{
		HandleCustomEvents();
		
		if (loadSavedData && levelNum == 0)
		{
			loadSavedData = false;
		}
		
		tempLevelNum = levelNum;
		Global.deletedObjects.Clear();
		
		if (!loadSavedData)
		{
			levelData = null;
			deletedObjects = null;
		}
		
		CallDeferred(nameof(UpdateScene));
		CallDeferred(nameof(UpdateMenu));
	}

	//загрузка уровня с сохраненными данными
	public void LoadLevel(int levelNum, Dictionary levelData, Array deletedObjects)
	{
		loadSavedData = true;
		this.levelData = levelData;
		this.deletedObjects = deletedObjects;
		LoadLevel(levelNum);
	}

	public void LoadObjectData(string objectKey)
	{
		if (levelData == null) return;
		if (!levelData.ContainsKey(objectKey)) return;

		//если это created-нод, у него хранится только имя
		//если это существующий нод, у него хранится путь от /root/Main...
		var node = currentScene?.GetNodeOrNull(objectKey);

		if (node is ISavable savable)
		{
			var objectData = (Dictionary)levelData[objectKey];
			savable.LoadData(objectData);
		}
	}

	private void LoadLevelData(Node scene)
	{
		//очищаем спавнер от предзаполненных вещей и создаем объект игрока в спавнере
		var playerSpawner = scene.GetNode<PlayerSpawner>("PlayerSpawner");
		playerSpawner.loadStartItems = false;

		//удаление удаленных в сохранении объектов
		foreach (string objPath in deletedObjects)
		{
			Global.AddDeletedObjectPath(objPath);
			var foundedObject = scene.GetNodeOrNull(objPath);
			foundedObject?.Free();
		}

		//создание создаваемых в сохранении объектов
		foreach (string objKey in levelData.Keys)
		{
			var objData = (Dictionary) levelData[objKey];
			
			if (objData == null
				|| !objData.ContainsKey("name")
				|| !objData["name"].ToString().StartsWith("Created_")
			   )
			{
				continue;
			}
			
			var filename = objData["fileName"].ToString();
			var parentPath = objData["parentPath"].ToString();

			var newNode = (PackedScene)GD.Load(filename);
			var newInstance = newNode.Instantiate();
			
			newInstance.Name = objData["name"].ToString();

			var parent = scene.GetNode(parentPath);
			parent?.AddChild(newInstance);
			
			if (!newInstance.IsInGroup("savable"))
			{
				newInstance.AddToGroup("savable");
			}
		}
	}

	private async void LoadLevelObjects(Node scene)
	{
		//ждем загрузки сцены
		await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

		foreach (string objKey in levelData.Keys)
		{
			//загрузка загружаемых объектов

			//если это created-нод, у него хранится только имя
			//если это существующий нод, у него хранится путь от /root/Main...
			Node node = scene.GetNodeOrNull(objKey);

			if (node is ISavable savable)
			{
				//исключение в LoadData одного объекта обрывало весь цикл: объекты после него (игрок с инвентарём,
				//триггеры) оставались в состоянии по умолчанию, а стартовые предметы при загрузке не выдаются (B-37)
				try
				{
					Dictionary objData = (Dictionary)levelData[objKey];
					savable.LoadData(objData);
				}
				catch (System.Exception e)
				{
					GD.PushError($"LevelsLoader: ошибка загрузки объекта '{objKey}': {e}");
				}
			}
		}
		
		deletedObjects = null;
		loadSavedData = false;
	}

	private async void DeleteLoadingMenu() 
	{
		if (currentLoading == null) return;
		
		await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
		
		currentLoading.QueueFree();
		currentLoading = null;
	}
	
	//финализатор .NET, сработавший во время Instantiate, ломает обёртки ресурсов (B-16):
	//старые обёртки уничтожаются заранее, на время самого Instantiate сборка мусора запрещена
	private static Node InstantiateWithoutGc(PackedScene scene)
	{
		System.GC.Collect();
		System.GC.WaitForPendingFinalizers();

		var noGc = false;
		try
		{
			noGc = System.GC.TryStartNoGCRegion(NO_GC_REGION_BYTES);
		}
		catch (System.Exception e)
		{
			GD.PushWarning($"LevelsLoader: NoGCRegion не включён: {e.Message}");
		}

		try
		{
			return scene.Instantiate();
		}
		finally
		{
			//если памяти не хватило, сборка уже прошла и режим закончился сам
			if (noGc && System.Runtime.GCSettings.LatencyMode == System.Runtime.GCLatencyMode.NoGCRegion)
			{
				System.GC.EndNoGCRegion();
			}
		}
	}

	public override void _Process(double delta)
	{
		if (loadingPath == null)
		{
			SetProcess(false);
			return;
		}

		var status = ResourceLoader.LoadThreadedGetStatus(loadingPath);
		if (status == ResourceLoader.ThreadLoadStatus.Loaded)
		{
			var resource = (PackedScene)ResourceLoader.LoadThreadedGet(loadingPath);
			loadingPath = null;

			var newScene = InstantiateWithoutGc(resource);

			if (loadSavedData)
			{
				LoadLevelData(newScene);
			}
			
			//до добавления в дерево: Jolt собирает коллизию сразу при добавлении (B-14)
			JoltScaleFix.FixTree(newScene, Transform3D.Identity);
			GetTree().Root.GetNode("Main").AddChild(newScene);
			currentScene = newScene;
			DeleteLoadingMenu();
			EmitSignal(SignalName.LevelLoaded);

			if (loadSavedData)
			{
				LoadLevelObjects(newScene);
			}
			
			EmitSignal(SignalName.SaveDataLoaded);
		}
		else if (status != ResourceLoader.ThreadLoadStatus.InProgress)
		{
			GD.PrintErr($"level loading failed ({status}): {loadingPath}");
			loadingPath = null;
		}
	}
}
