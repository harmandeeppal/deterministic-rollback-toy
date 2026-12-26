using UnityEngine;
using DeterministicRollback.Entities;
using DeterministicRollback.Networking;

namespace DeterministicRollback.DebugTools
{
    /// <summary>
    /// The playable demo. Builds everything from one component, so the scene file holds nothing else:
    /// a server, a client, three cubes, the controls, the error graph, and a camera that follows.
    /// Red is the server's truth, green is the client's prediction, blue is what the player would see.
    /// </summary>
    [DefaultExecutionOrder(100)] // place cubes and camera after the simulation and interpolation have run
    public class RollbackDemo : MonoBehaviour
    {
        private const float FloorTile = 4f;       // one repeat of the checker pattern, in units
        private const float FloorSize = 800f;
        private const float MinimumZoom = 6f;
        private const float ZoomSpeed = 4f;

        // Referenced by the scene so that Unity includes its shader in builds. Shapes made in code do not do that,
        // and would render bright pink.
        [SerializeField] private Material _surface;

        public ServerEntity Server { get; private set; }
        public ClientEntityBehaviour Client { get; private set; }
        public Transform ServerCube { get; private set; }
        public Transform PredictedCube { get; private set; }
        public Transform RenderedCube { get; private set; }
        public PredictionErrorGraph Graph { get; private set; }

        private Camera _camera;
        private Transform _floor;

        void Awake()
        {
            if (_surface == null) Debug.LogError("RollbackDemo needs a surface material, or builds render pink.", this);

            FakeNetworkPipe network = Child("Network").AddComponent<FakeNetworkBehaviour>().Network;

            var serverBehaviour = Child("Server").AddComponent<ServerEntityBehaviour>();
            serverBehaviour.Configure(network);
            Server = serverBehaviour.Server;

            Client = Child("Client").AddComponent<ClientEntityBehaviour>();
            Client.Configure(network);
            Client.autoMove = true;

            // Different shapes, so all three stay visible when they overlap.
            ServerCube = Cube("Server cube (truth)", new Color(0.9f, 0.2f, 0.2f), new Vector3(1f, 1f, 1f));
            PredictedCube = Cube("Predicted cube", new Color(0.2f, 0.8f, 0.3f), new Vector3(1.5f, 0.2f, 1.5f));
            RenderedCube = Cube("Rendered cube", new Color(0.25f, 0.5f, 1f), new Vector3(0.8f, 1.2f, 0.8f));
            RenderedCube.gameObject.AddComponent<InterpolatedEntity>().clientBehaviour = Client;

            GameObject ui = Child("UI");
            ui.AddComponent<SimulationUI>().Configure(Client, Server, network);
            Graph = ui.AddComponent<PredictionErrorGraph>();
            Graph.Configure(Client, Server);

            BuildFloor();
            BuildCameraAndLight();
        }

        void LateUpdate()
        {
            ServerCube.position = ToWorld(Server.CurrentState.position);
            if (Client.Client != null && Client.Client.HasJoined)
            {
                PredictedCube.position = ToWorld(Client.Client.GetState(Client.Client.CurrentTick).position);
            }

            FollowCubes();
        }

        private static Vector3 ToWorld(Vector2 position) => new Vector3(position.x, 0f, position.y);

        // The client runs further ahead as latency rises, so the view widens to keep both ends visible.
        private void FollowCubes()
        {
            Vector3 centre = (ServerCube.position + PredictedCube.position) * 0.5f;
            float gap = Vector3.Distance(ServerCube.position, PredictedCube.position);

            float zoom = Mathf.Max(MinimumZoom, gap);
            float blend = 1f - Mathf.Exp(-ZoomSpeed * Time.deltaTime);
            _camera.orthographicSize = Mathf.Lerp(_camera.orthographicSize, zoom, blend);
            _camera.transform.position = centre - _camera.transform.forward * 200f;

            // Moving by whole tiles makes the floor look endless while its pattern stays still.
            _floor.position = new Vector3(
                Mathf.Round(centre.x / FloorTile) * FloorTile, -0.6f, Mathf.Round(centre.z / FloorTile) * FloorTile);
        }

        private GameObject Child(string childName)
        {
            var child = new GameObject(childName);
            child.transform.SetParent(transform, false);
            return child;
        }

        private Transform Cube(string cubeName, Color color, Vector3 size)
        {
            Transform cube = Shape("Cube.fbx", cubeName);
            cube.localScale = size;
            cube.GetComponent<Renderer>().material.color = color;
            return cube;
        }

        // Uses Unity's built-in meshes directly. CreatePrimitive would also add a collider, which the simulation does not
        // need and web builds leave out, logging an error for each shape.
        private Transform Shape(string builtInMesh, string shapeName)
        {
            GameObject shape = Child(shapeName);
            shape.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>(builtInMesh);
            shape.AddComponent<MeshRenderer>().sharedMaterial = _surface;
            return shape.transform;
        }

        private void BuildFloor()
        {
            var dark = new Color(0.13f, 0.14f, 0.17f);
            var light = new Color(0.18f, 0.19f, 0.23f);
            var checker = new Texture2D(2, 2) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
            checker.SetPixels(new[] { dark, light, light, dark });
            checker.Apply();

            _floor = Shape("New-Plane.fbx", "Floor");
            _floor.localScale = Vector3.one * (FloorSize / 10f); // the built-in plane is 10 units wide
            Material material = _floor.GetComponent<Renderer>().material;
            material.mainTexture = checker;
            material.mainTextureScale = Vector2.one * (FloorSize / FloorTile);
        }

        private void BuildCameraAndLight()
        {
            _camera = Child("Camera").AddComponent<Camera>();
            _camera.tag = "MainCamera";
            _camera.orthographic = true;
            _camera.orthographicSize = MinimumZoom;
            _camera.farClipPlane = 1000f;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = new Color(0.13f, 0.14f, 0.17f);
            _camera.transform.rotation = Quaternion.Euler(60f, 0f, 0f);

            var sun = Child("Light").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
        }
    }
}
