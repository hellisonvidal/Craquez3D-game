Craquez 3D v1.13.1 - como aplicar no GitHub

1) SUBSTITUIR (mesmo caminho no repositorio; envie/arraste cada arquivo mantendo a pasta):
   VERSION
   CHANGELOG.md
   Packages/manifest.json
   ProjectSettings/GraphicsSettings.asset
   .github/workflows/android-release.yml
   Assets/Craquez/Scripts/Runtime/GoalkeeperAI.cs

2) APAGAR do repositorio (abra o arquivo no GitHub > ... > Delete file):
   Assets/UniversalRenderPipelineGlobalSettings.asset
   Assets/UniversalRenderPipelineGlobalSettings.asset.meta
   Assets/DefaultVolumeProfile.asset
   Assets/DefaultVolumeProfile.asset.meta

3) Faca o commit na main. O arquivo VERSION (1.13.1) dispara os builds Android e Windows e a Release.
   Dica: envie VERSION por ultimo (ou tudo no mesmo commit), para o build nao comecar com arquivos faltando.
