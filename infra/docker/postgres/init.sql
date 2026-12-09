-- Executado apenas na primeira inicialização do volume.
-- Database-per-service: cada microsserviço tem seu próprio banco.
CREATE DATABASE accounts;
CREATE DATABASE transfers;
CREATE DATABASE notifications;
CREATE DATABASE keycloak;
