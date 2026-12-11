import { bootstrapApplication } from '@angular/platform-browser';
import { buildAppConfig } from './app/app.config';
import { App } from './app/app';
import { loadRuntimeConfig } from './app/core/config/runtime-config';

// Primeiro a configuração do ambiente (/config.json), depois o Angular: o login precisa saber onde fica o Keycloak
loadRuntimeConfig()
  .then((runtime) => bootstrapApplication(App, buildAppConfig(runtime)))
  .catch((err) => console.error(err));
